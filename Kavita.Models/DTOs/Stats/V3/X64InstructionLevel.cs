using System.ComponentModel;

namespace Kavita.Models.DTOs.Stats.V3;

/// <summary>
/// For KavitaStats API Only
/// </summary>
public enum X64InstructionLevel
{
    [Description("x86-64-v1")]
    V1 = 1,
    // .NET 11 refuses to start below this level
    [Description("x86-64-v2")]
    V2 = 2,
    // .NET 11 ReadyToRun target on Windows and Linux; below it, more code is JIT compiled at startup
    [Description("x86-64-v3")]
    V3 = 3,
}
