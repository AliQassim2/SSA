using System.Management;

namespace SSA.App.Services;

public static class MachineInfo
{
    static string? cpuId;

    /// <summary>Processor id, as used by the activation key (same source as the v4 app).</summary>
    public static string CpuId
    {
        get
        {
            if (cpuId != null) return cpuId;
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT ProcessorId FROM Win32_Processor");
                foreach (var o in searcher.Get())
                    cpuId = o["ProcessorId"]?.ToString();
            }
            catch { }
            return cpuId ??= "";
        }
    }
}
