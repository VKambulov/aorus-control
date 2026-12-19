using System;
using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.IO;
using System.Runtime.InteropServices;
using AorusControl.Hardware;

namespace AorusControl
{
    internal sealed class TelemetryReading
    {
        internal int? CpuTemperature { get; set; }
        internal int? CpuLoad { get; set; }
        internal int? GpuTemperature { get; set; }
        internal int? GpuLoad { get; set; }
        internal int? CpuDutyPercent { get; set; }
        internal int? GpuDutyPercent { get; set; }
        internal int? CpuRpm { get; set; }
        internal int? GpuRpm { get; set; }
        internal int? MemoryLoad { get; set; }
        internal string MemoryUsed { get; set; }
    }

    internal static class TelemetryDisplay
    {
        internal const int MaxPwm = 229;
        internal const int PollIntervalMs = 2000;

        internal static int? DecodeTemperature(object data)
        {
            var value = ToInt(data);
            if (!value.HasValue || value.Value < 1 || value.Value > 120)
            {
                return null;
            }

            return value;
        }

        internal static int? DecodeRpm(object data)
        {
            var value = ToInt(data);
            if (!value.HasValue)
            {
                return null;
            }

            var raw = value.Value;
            return ((raw & 0xFF) * 256) + ((raw >> 8) & 0xFF);
        }

        internal static int? DecodeDutyPercent(object data)
        {
            var value = ToInt(data);
            if (!value.HasValue || value.Value < 0)
            {
                return null;
            }

            if (value.Value >= MaxPwm)
            {
                return 100;
            }

            return (value.Value * 100) / MaxPwm;
        }

        internal static string FormatTemperature(int? celsius)
        {
            return celsius.HasValue ? celsius.Value.ToString(CultureInfo.InvariantCulture) + "°" : "—";
        }

        internal static string FormatLoad(int? percent)
        {
            return percent.HasValue ? UiLanguage.Pick("загрузка ", "load ") + percent.Value.ToString(CultureInfo.InvariantCulture) + "%" : "—";
        }

        internal static string FormatFanPercent(int? cpuPercent, int? gpuPercent)
        {
            if (!cpuPercent.HasValue && !gpuPercent.HasValue)
            {
                return "—";
            }

            if (cpuPercent.HasValue && gpuPercent.HasValue && cpuPercent.Value != gpuPercent.Value)
            {
                return cpuPercent.Value.ToString(CultureInfo.InvariantCulture) + "% / " +
                    gpuPercent.Value.ToString(CultureInfo.InvariantCulture) + "%";
            }

            return (cpuPercent ?? gpuPercent).Value.ToString(CultureInfo.InvariantCulture) + "%";
        }

        internal static string FormatFanRpm(int? cpuRpm, int? gpuRpm)
        {
            if (!cpuRpm.HasValue && !gpuRpm.HasValue)
            {
                return "—";
            }

            return FormatRpmPart(cpuRpm) + " / " + FormatRpmPart(gpuRpm) + UiLanguage.Pick(" об/мин", " RPM");
        }

        internal static TelemetryReading Read(GigabyteWmi wmi)
        {
            if (wmi == null)
            {
                throw new ArgumentNullException("wmi");
            }

            var data = wmi.ReadGets(
                "getCpuTemp",
                "getGpuTemp1",
                "getRpm1",
                "getRpm2",
                "GetCPUFanDuty",
                "GetGPUFanDuty");
            var reading = new TelemetryReading
            {
                CpuTemperature = DecodeTemperature(data[0]),
                GpuTemperature = DecodeTemperature(data[1]),
                CpuRpm = DecodeRpm(data[2]),
                GpuRpm = DecodeRpm(data[3]),
                CpuDutyPercent = DecodeDutyPercent(data[4]),
                GpuDutyPercent = DecodeDutyPercent(data[5]),
                CpuLoad = ReadCpuLoad(),
                GpuLoad = ReadGpuLoad()
            };
            var info = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            if (GlobalMemoryStatusEx(ref info) && info.Total >= info.Available && info.Load <= 100)
            {
                reading.MemoryLoad = (int)info.Load;
                reading.MemoryUsed = ((info.Total - info.Available) / 1073741824.0).ToString("0.0", CultureInfo.CurrentCulture) + UiLanguage.Pick(" ГБ", " GB");
            }
            return reading;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            internal uint Length, Load;
            internal ulong Total, Available, PageFile, FreePageFile, Virtual, FreeVirtual, FreeExtended;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus info);

        private static string FormatRpmPart(int? rpm)
        {
            return rpm.HasValue ? rpm.Value.ToString(CultureInfo.InvariantCulture) : "—";
        }

        private static int? ToInt(object data)
        {
            if (data == null || data is string)
            {
                return null;
            }

            if (data is byte || data is sbyte || data is short || data is ushort || data is int || data is uint)
            {
                try
                {
                    return Convert.ToInt32(data, CultureInfo.InvariantCulture);
                }
                catch
                {
                    return null;
                }
            }

            return null;
        }

        private static int? ReadCpuLoad()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"root\CIMV2", "SELECT LoadPercentage FROM Win32_Processor"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    {
                        using (item)
                        {
                            var value = ToInt(item["LoadPercentage"]);
                            if (value.HasValue && value.Value >= 0 && value.Value <= 100)
                            {
                                return value;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static int? ReadGpuLoad()
        {
            try
            {
                var start = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
                    Arguments = "--query-gpu=utilization.gpu --format=csv,noheader,nounits",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var process = Process.Start(start))
                {
                    if (process == null)
                    {
                        return null;
                    }

                    var text = ProcessOutput.Read(process, 2000, out _);
                    if (text == null || process.ExitCode != 0) return null;
                    int value;
                    if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) &&
                        value >= 0 && value <= 100)
                    {
                        return value;
                    }
                }
            }
            catch
            {
            }

            return null;
        }
    }
}
