using System.IO;
using System.Runtime.InteropServices;
using OpenCvSharp;

namespace FrameBench.Services;

/// <summary>장비 연결 없이 사용자가 선택한 겹치는 사진을 OpenCV로 정합한다.</summary>
internal static class PanoramaStitcher
{
    static PanoramaStitcher()
    {
        NativeLibrary.SetDllImportResolver(typeof(Cv2).Assembly, (name, _, _) =>
        {
            if (name != "OpenCvSharpExtern")
            {
                return IntPtr.Zero;
            }

            string native = Path.Combine(AppContext.BaseDirectory, "FireCandidateValidator", "dll", "x64", "OpenCvSharpExtern.dll");
            return NativeLibrary.Load(native);
        });
    }

    /// <summary>선택한 사진에서 특징점을 찾아 파노라마를 만들고 PNG로 반환한다.</summary>
    internal static byte[] Stitch(IReadOnlyList<string> paths)
    {
        var frames = new List<Mat>(paths.Count);
        try
        {
            foreach (string path in paths)
            {
                var frame = Cv2.ImDecode(File.ReadAllBytes(path), ImreadModes.Color);
                frames.Add(frame);
                if (frame.Empty())
                {
                    throw new InvalidDataException("읽을 수 없는 사진이 포함되어 있습니다.");
                }
            }

            using var output = new Mat();
            if (!TryStitch(frames, output, Stitcher.Mode.Panorama) &&
                !TryStitch(frames, output, Stitcher.Mode.Scans))
            {
                throw new InvalidDataException("사진을 정합할 수 없습니다. 같은 장면이 충분히 겹치는 사진을 선택하세요.");
            }

            return output.ImEncode(".png");
        }
        finally
        {
            foreach (Mat frame in frames)
            {
                frame.Dispose();
            }
        }
    }

    /// <summary>지정한 투영 방식으로 사진을 정합하고 유효한 결과인지 확인한다.</summary>
    private static bool TryStitch(IReadOnlyList<Mat> frames, Mat output, Stitcher.Mode mode)
    {
        using var stitcher = Stitcher.Create(mode);
        return stitcher.Stitch(frames, output) == Stitcher.Status.OK && !output.Empty();
    }
}
