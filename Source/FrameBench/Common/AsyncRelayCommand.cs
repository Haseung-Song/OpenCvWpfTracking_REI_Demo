using System.Windows.Input;

namespace FrameBench.Common;

/// <summary>기존 화면에서 비동기 명령을 실행하고 예외를 전달한다.</summary>
internal sealed class AsyncRelayCommand(Func<Task> execute, Action<Exception> notify) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }

    /// <summary>연결된 모의 조작을 실행할 수 있는 상태를 반환한다.</summary>
    public bool CanExecute(object? parameter) => true;

    /// <summary>사용자 조작을 실행하고 문제가 발생하면 화면에 알린다.</summary>
    public async void Execute(object? parameter)
    {
        try
        {
            await execute();
        }
        catch (OperationCanceledException)
        {
            // 화면 종료 시 대기 중인 요청은 취소된다.
        }
        catch (Exception ex)
        {
            notify(ex);
        }
    }
}
