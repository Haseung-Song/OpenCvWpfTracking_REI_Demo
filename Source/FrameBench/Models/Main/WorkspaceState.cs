namespace FrameBench.Models;

public sealed record WorkspaceState(Region[]? Regions, Preset[]? Presets, OpticalCenter? EoOpticalCenter = null, OpticalCenter? IrOpticalCenter = null);
