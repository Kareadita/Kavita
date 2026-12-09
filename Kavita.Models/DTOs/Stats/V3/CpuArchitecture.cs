using System.ComponentModel;

namespace Kavita.Models.DTOs.Stats.V3;

/// <summary>
/// For KavitaStats API Only
/// </summary>
public enum CpuArchitecture
{
    [Description("Other")]
    Other = 0,
    [Description("x64")]
    X64 = 1,
    [Description("x86")]
    X86 = 2,
    [Description("Arm64")]
    Arm64 = 3,
    [Description("Arm")]
    Arm = 4,
}
