using RenderWatch.App.Services;
using RenderWatch.Core.Models;

namespace RenderWatch.App.ViewModels;

internal static class SystemPowerReading
{
    internal static (double? Watts, string Caption, string Hint) Calculate(
        HardwareMetrics? metrics, HardwareMetrics displayedGpu, BatteryReading? battery)
    {
        static bool IsUsable(double? value) => value is double watts && double.IsFinite(watts) && watts > 0;

        double? cpu = metrics?.CpuPowerIsEstimated == false && IsUsable(metrics.CpuPowerWatts)
            ? metrics.CpuPowerWatts
            : null;
        double? gpu = (!displayedGpu.GpuPowerIsIntegrated || !cpu.HasValue) && IsUsable(displayedGpu.GpuPowerWatts)
            ? displayedGpu.GpuPowerWatts
            : null;

        string WithGpu(string hint) => gpu.HasValue && metrics?.GpuPowerWatts != gpu
            ? hint + " Использовано последнее доступное показание GPU."
            : hint;

        return (battery, metrics) switch
        {
            ({ Mode: BatteryMode.OnBattery, Watts: var watts }, _) when IsUsable(watts) =>
                (watts, "Расход", "Мощность, которую ноутбук берёт из аккумулятора."),
            (_, { PowerSupplyOutputWatts: var watts }) when IsUsable(watts) =>
                (watts, "Расход", "Мощность, которую блок питания отдаёт комплектующим."),
            ({ Mode: BatteryMode.Charging, Watts: var watts }, _) when IsUsable(watts) && (cpu.HasValue || gpu.HasValue) =>
                (watts + cpu.GetValueOrDefault() + gpu.GetValueOrDefault(), "От адаптера",
                    WithGpu(cpu.HasValue && gpu.HasValue
                        ? "Учтены процессор, дискретная видеокарта и зарядка аккумулятора."
                        : cpu.HasValue
                            ? "Учтены процессор и зарядка аккумулятора."
                            : "Учтены видеокарта и зарядка аккумулятора.")),
            (_, { PlatformPowerWatts: var watts }) when IsUsable(watts) =>
                (watts, "Платформа", "Показания аппаратного датчика CPU Platform. Охват датчика зависит от модели ноутбука или ПК."),
            ({ Mode: BatteryMode.Charging, Watts: var watts }, _) when IsUsable(watts) =>
                (watts, "От адаптера", "Доступно только измерение мощности, которую получает аккумулятор."),
            _ when cpu.HasValue && gpu.HasValue =>
                (cpu + gpu, "CPU + GPU", WithGpu("Сумма показаний процессора и дискретной видеокарты.")),
            _ when cpu.HasValue => (cpu, "CPU", "Мощность по датчику процессора."),
            _ when gpu.HasValue => (gpu, "GPU", WithGpu("Мощность по датчику видеокарты.")),
            _ => (null, "Расход", "Доступные датчики не сообщают мощность.")
        };
    }
}
