using System.IO;
using System.Windows;
using FrameBench.Services;
using FrameBench.ViewModels;

namespace FrameBench;

/// <summary>화면에 사용할 ViewModel과 독립적인 로컬 서비스를 구성한다.</summary>
public partial class App : Application
{
    /// <summary>사용자별 저장소와 모의 카메라를 메인 ViewModel에 주입한다.</summary>
    internal static MainViewModel CreateMainViewModel(IMainWindowInteraction interaction)
    {
        string path = AppContext.GetData("FrameBench.WorkspacePath") as string ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FrameBench", "workspace.json");

        var workspace = new WorkspaceViewModel(new SimulatedCameraControl(), new WorkspaceStore(path));
        return new MainViewModel(workspace, interaction);
    }
}