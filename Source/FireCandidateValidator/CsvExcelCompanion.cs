using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;

namespace OpenCvWpfTracking.Services.Configuration
{
    // CSV가 기준 원본이며 XLSX는 가운데 정렬된 파생 보기로 Excel 설치에 의존하지 않는다.
    public static class CsvExcelCompanion
    {
        private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        private static readonly object Sync = new object();

        private static readonly Dictionary<string, DateTime> Pending = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        // 읽기 공유 설정이 기록 추가를 막지 않도록 경로별 동기화를 사용한다.
        // CSV 전체 경로별 잠금을 공유하되 XLSX 압축 생성 중에는 잠금을 잡지 않는다.
        private static readonly Dictionary<string, object> CsvFileLocks = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// CSV 전체 경로별로 공유할 잠금 객체를 반환해 읽기·추가 기록 충돌을 막는다.
        /// </summary>
        internal static object GetCsvFileLock(string path)
        {
            string key = Path.GetFullPath(path);

            lock (Sync)
            {
                object gate;

                if (!CsvFileLocks.TryGetValue(key, out gate))
                {
                    CsvFileLocks[key] = gate = new object();
                }

                return gate;
            }
        }

        // 초기화 시 변환 작업을 시작하고 타이머의 수명을 유지한다. 직접 읽는 코드가 없어도 제거하지 않는다.
        private static readonly Timer Worker = new Timer(Drain, null, 2000, 2000);

        private static int Busy;

        /// <summary>
        /// CSV의 Excel 보기 생성을 예약해 화면의 기록 추가 작업과 분리한다.
        /// </summary>
        public static void Schedule(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            lock (Sync)
            {
                if (!Pending.ContainsKey(path))
                {
                    Pending[path] = DateTime.UtcNow;
                }
            }
        }

        /// <summary>
        /// 예약된 CSV 변환 작업을 순서대로 처리한다.
        /// </summary>
        private static void Drain(object state)
        {
            if (Interlocked.CompareExchange(ref Busy, 1, 0) != 0)
            {
                return;
            }

            try
            {
                string[] paths;

                lock (Sync)
                {
                    paths = Pending.Where(p => (DateTime.UtcNow - p.Value).TotalSeconds >= 2).Take(4).Select(p => p.Key).ToArray();

                    foreach (string p in paths)
                    {
                        Pending.Remove(p);
                    }
                }

                foreach (string path in paths)
                {
                    Create(path);
                }
            }
            finally
            {
                Interlocked.Exchange(ref Busy, 0);
            }
        }

        /// <summary>
        /// CSV를 읽어 같은 내용의 서식 있는 XLSX 파생 보기를 만든다.
        /// </summary>
        public static bool Create(string csvPath)
        {
            string temp = null;

            try
            {
                if (!File.Exists(csvPath))
                {
                    return false;
                }

                if (new FileInfo(csvPath).Length > 128000000)
                {
                    throw new InvalidDataException("Excel companion exceeds size limit; CSV retained.");
                }

                string snapshot;

                lock (GetCsvFileLock(csvPath))
                {
                    using (var stream = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                    {
                        snapshot = reader.ReadToEnd();
                    }
                }

                // 파싱·Excel 압축 작업이 화면의 이력 기록을 지연하지 않게 한다.
                List<List<string>> rows = Parse(snapshot);

                if (rows.Count == 0 || rows.Count > 1048576 || rows.Any(r => r.Count > 16384))
                {
                    throw new InvalidDataException("Excel row/column limit; CSV retained.");
                }

                const string sheetName = "Data";

                string destination = Path.ChangeExtension(csvPath, "xlsx");

                temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";

                using (var file = File.Create(temp))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    Part(zip, "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");

                    Part(zip, "_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");

                    Part(zip, "xl/workbook.xml", "<workbook xmlns=\"" + Ns + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"" + sheetName + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");

                    Part(zip, "xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");

                    Part(zip, "xl/styles.xml", Styles());

                    using (var entry = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest).Open())
                    using (var x = XmlWriter.Create(entry, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CheckCharacters = true }))
                    {
                        x.WriteStartElement("worksheet", Ns);

                        x.WriteStartElement("sheetViews", Ns);

                        x.WriteStartElement("sheetView", Ns);

                        x.WriteAttributeString("workbookViewId", "0");

                        x.WriteAttributeString("showGridLines", "0");

                        x.WriteStartElement("pane", Ns);

                        x.WriteAttributeString("ySplit", "1");

                        x.WriteAttributeString("topLeftCell", "A2");

                        x.WriteAttributeString("activePane", "bottomLeft");

                        x.WriteAttributeString("state", "frozen");

                        x.WriteEndElement();

                        x.WriteEndElement();

                        x.WriteEndElement();

                        int columns = rows.Max(r => r.Count);

                        var widths = new double[columns];

                        for (int col = 0; col < columns; col++)
                        {
                            widths[col] = Math.Min(48, Math.Max(Math.Max(12, col < rows[0].Count ? rows[0][col].Sum(c => c > 255 ? 2 : 1) * 1.25 + 4 : 12), rows.Take(2000).Where(r => r.Count > col).Select(r => r[col].Sum(c => c > 255 ? 2 : 1) + 2.0).DefaultIfEmpty(12).Max()));
                        }

                        x.WriteStartElement("cols", Ns);

                        for (int col = 0; col < columns; col++)
                        {
                            x.WriteStartElement("col", Ns);

                            x.WriteAttributeString("min", (col + 1).ToString());

                            x.WriteAttributeString("max", (col + 1).ToString());

                            x.WriteAttributeString("width", widths[col].ToString(CultureInfo.InvariantCulture));

                            x.WriteAttributeString("customWidth", "1");

                            x.WriteEndElement();
                        }

                        x.WriteEndElement();

                        x.WriteStartElement("sheetData", Ns);

                        for (int row = 0; row < rows.Count; row++)
                        {
                            x.WriteStartElement("row", Ns);

                            x.WriteAttributeString("r", (row + 1).ToString());

                            double height = row == 0 ? 42 : 24;

                            for (int col = 0; col < rows[row].Count; col++)
                            {
                                height = Math.Max(height, Math.Ceiling(rows[row][col].Sum(c => c > 255 ? 2 : 1) / widths[col]) * 16 + 8);
                            }

                            x.WriteAttributeString("ht", Math.Min(409, height).ToString(CultureInfo.InvariantCulture));

                            x.WriteAttributeString("customHeight", "1");

                            for (int col = 0; col < rows[row].Count; col++)
                            {
                                Cell(x, Column(col) + (row + 1), rows[row][col], col < rows[0].Count ? rows[0][col] : "", row == 0);
                            }

                            x.WriteEndElement();
                        }

                        x.WriteEndElement();

                        x.WriteStartElement("autoFilter", Ns);

                        x.WriteAttributeString("ref", "A1:" + Column(columns - 1) + rows.Count);

                        x.WriteEndElement();

                        x.WriteEndElement();
                    }
                }

                if (File.Exists(destination))
                {
                    File.Replace(temp, destination, null);
                }
                else
                {
                    File.Move(temp, destination);
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("[CSV XLSX] Excel view not updated / CSV retained / " + ex.GetType().Name);

                return false;
            }
            finally
            {
                if (temp != null && File.Exists(temp))
                {
                    try
                    {
                        File.Delete(temp);
                    }
                    catch (IOException)
                    {
                    }
                }
            }
        }

        /// <summary>
        /// 셀 주소·열 종류에 맞춰 값과 표시 서식을 XLSX 셀 XML로 기록한다.
        /// </summary>
        private static void Cell(XmlWriter x, string address, string value, string header, bool title)
        {
            value = value ?? "";

            if (value.Length > 32767)
            {
                throw new InvalidDataException("Excel cell too long; CSV retained.");
            }

            int style = title ? 1 : 0;

            string type = "inlineStr", serialized = value;

            string key = (header ?? "").ToUpperInvariant();

            double number;

            DateTimeOffset date;

            bool flag;

            if (!title)
            {
                if ((key.Contains("TIME") || key.EndsWith("_AT")) && DateTimeOffset.TryParse(value.StartsWith("=\"") && value.EndsWith("\"") ? value.Substring(2, value.Length - 3) : value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                {
                    type = "n";
                    style = 2;

                    serialized = date.DateTime.ToOADate().ToString("R", CultureInfo.InvariantCulture);
                }
                else if ((key.Contains("SCORE") || key.Contains("CONFIDENCE") || key.Contains("RATIO")) && value.EndsWith("%") && double.TryParse(value.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                {
                    type = "n";
                    style = 3;

                    serialized = (number / 100).ToString("R", CultureInfo.InvariantCulture);
                }
                else if (NumericHeader(key) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !double.IsNaN(number) && !double.IsInfinity(number))
                {
                    type = "n";

                    serialized = number.ToString("R", CultureInfo.InvariantCulture);
                }
                else if (new[]
                {
                    "EOHTTPS",
                    "POSITIONSENSORS",
                    "DETECTED"
                }.Contains(key) && bool.TryParse(value, out flag))
                {
                    type = "b";

                    serialized = flag ? "1" : "0";
                }
            }

            x.WriteStartElement("c", Ns);

            x.WriteAttributeString("r", address);

            x.WriteAttributeString("s", style.ToString());

            x.WriteAttributeString("t", type);

            if (type == "inlineStr")
            {
                x.WriteStartElement("is", Ns);

                x.WriteStartElement("t", Ns);

                x.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");

                x.WriteString(value);

                x.WriteEndElement();

                x.WriteEndElement();
            }
            else
            {
                x.WriteElementString("v", Ns, serialized);
            }

            x.WriteEndElement();
        }

        /// <summary>
        /// CSV 열 이름이 숫자 표시용 열인지 구분한다.
        /// </summary>
        private static bool NumericHeader(string key)
        {
            return new[]
            {
                "SAVED_ORDER",
                "NUMBER",
                "PAN_OR_L_SPEED",
                "TILT_OR_L_DELAY",
                "EO_ZOOM_OR_W_SPEED",
                "EO_FOCUS_OR_W_DELAY",
                "IR_ZOOM",
                "IR_FOCUS",
                "EVENTID",
                "PIXELWIDTH",
                "PIXELHEIGHT",
                "PIXELAREA",
                "OBJECTCOUNT",
                "CONFIDENCE",
                "VISIONSCORE",
                "FRAME",
                "CANDIDATE",
                "X",
                "Y",
                "WIDTH",
                "HEIGHT",
                "AREA_RATIO",
                "AGENTPORT"
            }.Contains(key);
        }

        /// <summary>
        /// 열 번호를 Excel 셀 주소에 사용하는 열 이름으로 변환한다.
        /// </summary>
        private static string Column(int index)
        {
            string result = "";

            for (index++; index > 0; index = (index - 1) / 26)
            {
                result = (char)('A' + (index - 1) % 26) + result;
            }

            return result;
        }

        /// <summary>
        /// 지정한 XML 내용을 XLSX 압축 파일의 구성 항목으로 기록한다.
        /// </summary>
        private static void Part(ZipArchive zip, string name, string xml)
        {
            using (var s = zip.CreateEntry(name, CompressionLevel.Fastest).Open())
            using (var w = new StreamWriter(s, new UTF8Encoding(false)))
            {
                w.Write(xml);
            }
        }

        /// <summary>
        /// CSV 파생 Excel 문서의 정렬·글꼴·표시 형식 XML을 만든다.
        /// </summary>
        private static string Styles()
        {
            string alignment = "<alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/>";

            return "<styleSheet xmlns=\"" + Ns + "\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"yyyy-mm-dd hh:mm:ss\"/></numFmts><fonts count=\"2\"><font><sz val=\"10\"/><name val=\"Malgun Gothic\"/></font><font><b/><sz val=\"10\"/><color rgb=\"FFFFFFFF\"/><name val=\"Malgun Gothic\"/></font></fonts><fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF344550\"/><bgColor indexed=\"64\"/></patternFill></fill></fills><borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs><cellXfs count=\"4\">" + string.Concat(new[] { 0, 0, 164, 10 }.Select((format, i) => "<xf numFmtId=\"" + format + "\" fontId=\"" + (i == 1 ? 1 : 0) + "\" fillId=\"" + (i == 1 ? 2 : 0) + "\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\" applyNumberFormat=\"1\">" + alignment + "</xf>")) + "</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>";
        }

        /// <summary>
        /// 따옴표·쉼표·줄바꿈과 BOM을 처리해 CSV 전체 내용을 행·필드 목록으로 나눈다.
        /// </summary>
        internal static List<List<string>> Parse(string text)
        {
            text = text.TrimStart('\uFEFF');

            var rows = new List<List<string>>();

            var row = new List<string>();

            var field = new StringBuilder();

            bool quote = false, closed = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (quote)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            field.Append('"');

                            i++;
                        }
                        else
                        {
                            quote = false;
                            closed = true;
                        }
                    }
                    else
                    {
                        field.Append(c);
                    }

                    continue;
                }

                if (c == '"')
                {
                    if (field.Length > 0 || closed)
                    {
                        throw new FormatException("Invalid CSV quote.");
                    }

                    quote = true;

                    continue;
                }

                if (c == ',' || c == '\r' || c == '\n')
                {
                    row.Add(field.ToString());

                    field.Clear();

                    closed = false;

                    if (c != ',')
                    {
                        rows.Add(row);

                        row = new List<string>();

                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                        {
                            i++;
                        }
                    }
                }
                else
                {
                    if (closed)
                    {
                        throw new FormatException("Invalid CSV field.");
                    }

                    field.Append(c);
                }
            }

            if (quote)
            {
                throw new FormatException("Unclosed CSV quote.");
            }

            if (field.Length > 0 || row.Count > 0 || closed)
            {
                row.Add(field.ToString());

                rows.Add(row);
            }

            return rows;
        }
    }
}
