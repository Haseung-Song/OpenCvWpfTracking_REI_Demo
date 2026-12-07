using System.Diagnostics;
using FrameBench.Models;

namespace FrameBench.Services;

/// <summary>
/// 채널별 자세를 메모리에서 계산하는 모의 카메라다.
/// UI 스레드에서 사용할 수 있도록 상태를 단일 호출 흐름에서 관리한다.
/// </summary>
public sealed class SimulatedCameraControl : ICameraControl
{
    private sealed class State
    {
        public CameraPose Pose { get; set; } = CameraPose.Home;

        public double Horizontal { get; set; }

        public double Vertical { get; set; }

        public long LastUpdate { get; set; } = Stopwatch.GetTimestamp();
    }

    private readonly Dictionary<Channel, State> _states = new()
    {
        [Channel.Visible] = new State(),
        [Channel.Thermal] = new State()
    };

    /// <summary>
    /// 지정 채널의 수평·수직 이동을 시작한다. 입력은 -1부터 1까지다.
    /// </summary>
    public ValueTask StartMoveAsync(Channel channel, double horizontal, double vertical, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!double.IsFinite(horizontal) || !double.IsFinite(vertical))
        {
            throw new ArgumentOutOfRangeException(nameof(horizontal));
        }

        State state = Advance(channel);
        state.Horizontal = Math.Clamp(horizontal, -1, 1);
        state.Vertical = Math.Clamp(vertical, -1, 1);

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 이동 중인 카메라를 현재 자세에서 정지한다.
    /// </summary>
    public ValueTask StopAsync(Channel channel, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        State state = Advance(channel);
        state.Horizontal = 0;
        state.Vertical = 0;

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 저장 위치나 확대 값을 지정 채널에 적용한다.
    /// </summary>
    public ValueTask SetPoseAsync(Channel channel, CameraPose pose, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!pose.IsFinite)
        {
            throw new ArgumentOutOfRangeException(nameof(pose));
        }

        State state = Advance(channel);
        state.Horizontal = 0;
        state.Vertical = 0;
        state.Pose = pose.Clamp();

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 마지막 갱신 이후 움직인 시간을 반영해 현재 자세를 읽는다.
    /// </summary>
    public ValueTask<CameraPose> ReadPoseAsync(Channel channel, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return ValueTask.FromResult(Advance(channel).Pose);
    }

    /// <summary>카메라 위치와 진행 중인 이동을 유지하며 모의 렌즈를 조정한다.</summary>
    public ValueTask AdjustLensAsync(Channel channel, double zoom, double focus, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        State state = Advance(channel);
        state.Pose = (state.Pose with { Zoom = zoom, Focus = focus }).Clamp();
        return ValueTask.CompletedTask;
    }

    /// <summary>지난 시간 동안의 이동을 계산해 현재 채널 상태를 갱신한다.</summary>
    private State Advance(Channel channel)
    {
        State state = _states[channel];
        long now = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(state.LastUpdate, now).TotalSeconds;
        state.LastUpdate = now;

        CameraPose pose = state.Pose;
        state.Pose = new CameraPose(
            pose.Pan + state.Horizontal * elapsed * 35,
            pose.Tilt + state.Vertical * elapsed * 20,
            pose.Zoom, pose.Focus).Clamp();

        return state;
    }
}
