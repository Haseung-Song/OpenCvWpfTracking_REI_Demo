using FrameBench.Models;

namespace FrameBench.Services;

/// <summary>
/// 화면의 이동·정지 요청을 전송 방식과 분리한다.
/// 실제 장비 구현에서는 응답, 시간 제한, 연결 종료를 이 계약 뒤에서 처리한다.
/// </summary>
public interface ICameraControl
{
    /// <summary>지정한 채널과 방향, 속도로 연속 이동을 요청한다.</summary>
    ValueTask StartMoveAsync(Channel channel, double horizontal, double vertical, CancellationToken cancellationToken);

    /// <summary>지정 채널의 연속 이동을 끝낸다.</summary>
    ValueTask StopAsync(Channel channel, CancellationToken cancellationToken);

    /// <summary>지정 채널의 방향과 배율, 초점을 적용한다.</summary>
    ValueTask SetPoseAsync(Channel channel, CameraPose pose, CancellationToken cancellationToken);

    /// <summary>지정 채널의 현재 자세를 반환한다.</summary>
    ValueTask<CameraPose> ReadPoseAsync(Channel channel, CancellationToken cancellationToken);
    /// <summary>현재 팬·틸트 이동을 유지한 채 배율과 초점 값을 적용한다.</summary>
    ValueTask AdjustLensAsync(Channel channel, double zoom, double focus, CancellationToken cancellationToken);
}
