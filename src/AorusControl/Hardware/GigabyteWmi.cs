using System;
using System.Collections.Generic;
using System.Management;
using System.Threading;
using System.Threading.Tasks;

namespace AorusControl.Hardware
{
    internal enum ChargePolicyState
    {
        Unknown = 0,
        Full = 1,
        Limited = 2
    }

    internal sealed class WmiClassProbe
    {
        internal WmiClassProbe(bool classAvailable, bool instanceAvailable, ISet<string> methods, string error)
        {
            ClassAvailable = classAvailable;
            InstanceAvailable = instanceAvailable;
            Methods = methods ?? new HashSet<string>(StringComparer.Ordinal);
            Error = error;
        }

        internal bool ClassAvailable { get; private set; }
        internal bool InstanceAvailable { get; private set; }
        internal ISet<string> Methods { get; private set; }
        internal string Error { get; private set; }
    }

    internal sealed class GigabyteWmi
    {
        internal const string NamespacePath = @"ROOT\WMI";
        internal const string SetClassName = "GB_WMIACPI_Set";
        internal const string GetClassName = "GB_WMIACPI_Get";

        private readonly TimeSpan _deadline;
        private readonly SemaphoreSlim _hardwareGate;
        private readonly Func<string, IDictionary<string, object>, Task> _invokeOverride;
        private readonly Func<Task<object>> _chargePolicyOverride;

        internal GigabyteWmi()
            : this(TimeSpan.FromSeconds(5), null)
        {
        }

        internal GigabyteWmi(TimeSpan deadline)
            : this(deadline, null)
        {
        }

        internal GigabyteWmi(
            TimeSpan deadline,
            Func<string, IDictionary<string, object>, Task> invokeOverride)
            : this(deadline, invokeOverride, null)
        {
        }

        internal GigabyteWmi(
            TimeSpan deadline,
            Func<string, IDictionary<string, object>, Task> invokeOverride,
            Func<Task<object>> chargePolicyOverride)
        {
            if (deadline <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("deadline");
            }

            _deadline = deadline;
            _hardwareGate = new SemaphoreSlim(1, 1);
            _invokeOverride = invokeOverride;
            _chargePolicyOverride = chargePolicyOverride;
        }

        internal static WmiClassProbe Probe(string className)
        {
            var methods = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                using (var managementClass = new ManagementClass(NamespacePath, className, null))
                {
                    managementClass.Get();
                    foreach (MethodData method in managementClass.Methods)
                    {
                        methods.Add(method.Name);
                    }

                    try
                    {
                    var instanceAvailable = false;
                    using (var instances = managementClass.GetInstances())
                    {
                        foreach (ManagementObject instance in instances)
                        {
                            instanceAvailable = true;
                            instance.Dispose();
                            break;
                        }
                    }

                    return new WmiClassProbe(true, instanceAvailable, methods, null);
                    }
                    catch (Exception exception)
                    {
                        return new WmiClassProbe(true, false, methods, "Instance enumeration: " + exception.GetBaseException().Message);
                    }
                }
            }
            catch (Exception exception)
            {
                return new WmiClassProbe(false, false, methods, exception.GetBaseException().Message);
            }
        }

        internal Task SetFixedFanStatus(ushort data)
        {
            return WriteAsync("SetFixedFanStatus", new Dictionary<string, object> { { "Data", data } });
        }

        internal Task SetStepFanStatus(ushort data)
        {
            return WriteAsync("SetStepFanStatus", new Dictionary<string, object> { { "Data", data } });
        }

        internal Task SetAutoFanStatus(ushort data)
        {
            return WriteAsync("SetAutoFanStatus", new Dictionary<string, object> { { "Data", data } });
        }

        internal Task SetNvThermalTarget(ushort data)
        {
            return WriteAsync("SetNvThermalTarget", new Dictionary<string, object> { { "Data", data } });
        }

        internal Task SetFixedFanSpeed(byte data)
        {
            return WriteAsync("SetFixedFanSpeed", new Dictionary<string, object> { { "Data", data } });
        }

        internal Task SetGPUFanDuty(byte data)
        {
            return WriteAsync("SetGPUFanDuty", new Dictionary<string, object> { { "Data", data } });
        }

        internal Task SetFanIndexValue(byte index, byte temperature, byte value)
        {
            return WriteAsync(
                "SetFanIndexValue",
                new Dictionary<string, object>
                {
                    { "Index", index },
                    { "Temperture", temperature },
                    { "Value", value }
                });
        }

        internal Task ApplyChargeLimit(ChargeLimit limit)
        {
            int policy;
            int stop;
            switch (limit)
            {
                case ChargeLimit.Full:
                    policy = 0;
                    stop = 100;
                    break;
                case ChargeLimit.Balanced:
                    policy = 4;
                    stop = 80;
                    break;
                case ChargeLimit.Lifespan:
                    policy = 4;
                    stop = 60;
                    break;
                default:
                    throw new ArgumentOutOfRangeException("limit");
            }

            return ApplyChargeLimitAsync(policy, stop);
        }

        private async Task ApplyChargeLimitAsync(int policy, int stop)
        {
            await WriteAsync("SetChargePolicy", new Dictionary<string, object> { { "Data", policy } }).ConfigureAwait(false);
            await WriteAsync("SetChargeStop", new Dictionary<string, object> { { "Data", stop } }).ConfigureAwait(false);
        }

        internal Task SetDynamicBoostStatus(bool enabled)
        {
            return WriteAsync(
                "SetDynamicBoostStatus",
                new Dictionary<string, object> { { "Data", (ushort)(enabled ? 1 : 0) } });
        }

        internal async Task<ChargePolicyState> GetChargePolicy()
        {
            object data;
            try
            {
                data = await ReadChargePolicyData().ConfigureAwait(false);
            }
            catch
            {
                return ChargePolicyState.Unknown;
            }

            if (data is byte || data is sbyte || data is short || data is ushort || data is int ||
                data is uint || data is long || data is ulong)
            {
                uint value;
                try
                {
                    value = Convert.ToUInt32(data);
                }
                catch
                {
                    return ChargePolicyState.Unknown;
                }

                return value == 0 ? ChargePolicyState.Full :
                    (value == 4 ? ChargePolicyState.Limited : ChargePolicyState.Unknown);
            }

            return ChargePolicyState.Unknown;
        }

        private async Task<object> ReadChargePolicyData()
        {
            await _hardwareGate.WaitAsync().ConfigureAwait(false);
            Task<object> underlying;
            try
            {
                underlying = _chargePolicyOverride == null
                    ? Task.Run(InvokeChargePolicySynchronously)
                    : _chargePolicyOverride();
                if (underlying == null)
                {
                    throw new InvalidOperationException("WMI charge-policy getter returned no task.");
                }
            }
            catch
            {
                _hardwareGate.Release();
                throw;
            }

            var completed = await Task.WhenAny(underlying, Task.Delay(_deadline)).ConfigureAwait(false);
            if (!ReferenceEquals(completed, underlying))
            {
                _ = underlying.ContinueWith(
                    completedTask =>
                    {
                        try
                        {
                            completedTask.GetAwaiter().GetResult();
                        }
                        catch
                        {
                        }

                        _hardwareGate.Release();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                throw new TimeoutException("WMI call exceeded its 5-second deadline.");
            }

            try
            {
                return await underlying.ConfigureAwait(false);
            }
            finally
            {
                _hardwareGate.Release();
            }
        }

        internal object[] ReadGets(params string[] methods)
        {
            if (methods == null || methods.Length == 0)
            {
                throw new ArgumentException("At least one Get method is required.", "methods");
            }

            for (var index = 0; index < methods.Length; index++)
            {
                ValidateGetMethod(methods[index]);
            }

            _hardwareGate.Wait();
            try
            {
                var values = new object[methods.Length];
                for (var index = 0; index < methods.Length; index++)
                {
                    try
                    {
                        values[index] = InvokeGetSynchronously(methods[index]);
                    }
                    catch
                    {
                        values[index] = null;
                    }
                }

                return values;
            }
            finally
            {
                _hardwareGate.Release();
            }
        }

        internal async Task WriteAsync(string method, IDictionary<string, object> arguments)
        {
            ValidateArguments(method, arguments);
            await _hardwareGate.WaitAsync().ConfigureAwait(false);

            Task underlying;
            try
            {
                underlying = _invokeOverride == null
                    ? Task.Run(() => InvokeSynchronously(method, arguments))
                    : _invokeOverride(method, new Dictionary<string, object>(arguments, StringComparer.Ordinal));
                if (underlying == null)
                {
                    throw new InvalidOperationException("WMI writer returned no task.");
                }
            }
            catch
            {
                _hardwareGate.Release();
                throw;
            }

            var completed = await Task.WhenAny(underlying, Task.Delay(_deadline)).ConfigureAwait(false);
            if (!ReferenceEquals(completed, underlying))
            {
                _ = underlying.ContinueWith(
                    completedTask =>
                    {
                        try
                        {
                            completedTask.GetAwaiter().GetResult();
                        }
                        catch
                        {
                            // The timed-out caller owns the deadline; the worker still owns completion.
                        }

                        _hardwareGate.Release();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                throw new TimeoutException("WMI call exceeded its 5-second deadline.");
            }

            try
            {
                await underlying.ConfigureAwait(false);
            }
            finally
            {
                _hardwareGate.Release();
            }
        }

        internal async Task WaitForIdleAsync()
        {
            await _hardwareGate.WaitAsync().ConfigureAwait(false);
            _hardwareGate.Release();
        }

        private static void ValidateGetMethod(string method)
        {
            if (method == "getCpuTemp" || method == "getGpuTemp1" || method == "getRpm1" ||
                method == "getRpm2" || method == "GetCPUFanDuty" || method == "GetGPUFanDuty")
            {
                return;
            }

            throw new ArgumentException("Unsupported telemetry WMI getter.", "method");
        }

        private static void ValidateArguments(string method, IDictionary<string, object> arguments)
        {
            if (string.IsNullOrEmpty(method) || arguments == null)
            {
                throw new ArgumentException("A WMI method and named arguments are required.");
            }

            if (method == "SetFanIndexValue")
            {
                if (arguments.Count != 3)
                {
                    throw new ArgumentException("SetFanIndexValue requires exactly Index, Temperture, and Value.", "arguments");
                }

                RequireByte(arguments, "Index");
                RequireByte(arguments, "Temperture");
                RequireByte(arguments, "Value");
                return;
            }

            if (method == "SetFixedFanSpeed" || method == "SetGPUFanDuty")
            {
                RequireData(arguments, true);
                return;
            }

            if (method == "SetFixedFanStatus" || method == "SetStepFanStatus" ||
                method == "SetAutoFanStatus" || method == "SetNvThermalTarget")
            {
                RequireData(arguments, false);
                return;
            }

            if (method == "SetChargePolicy" || method == "SetChargeStop")
            {
                RequireData(arguments, typeof(int));
                return;
            }

            if (method == "SetDynamicBoostStatus")
            {
                RequireData(arguments, typeof(ushort));
                return;
            }

            throw new ArgumentException("Unsupported fan WMI method.", "method");
        }

        private static void RequireData(IDictionary<string, object> arguments, bool byteData)
        {
            if (arguments.Count != 1 || !arguments.ContainsKey("Data"))
            {
                throw new ArgumentException("WMI input must contain only Data.", "arguments");
            }

            if (byteData)
            {
                RequireByte(arguments, "Data");
            }
            else if (!(arguments["Data"] is ushort))
            {
                throw new ArgumentException("Boolean WMI Data must be ushort.", "arguments");
            }
        }

        private static void RequireData(IDictionary<string, object> arguments, Type dataType)
        {
            if (arguments.Count != 1 || !arguments.ContainsKey("Data") || arguments["Data"] == null ||
                arguments["Data"].GetType() != dataType)
            {
                throw new ArgumentException("WMI Data has an invalid CLR type.", "arguments");
            }
        }

        private static void RequireByte(IDictionary<string, object> arguments, string name)
        {
            if (!arguments.ContainsKey(name) || !(arguments[name] is byte))
            {
                throw new ArgumentException("WMI " + name + " must be byte.", "arguments");
            }
        }

        private static void InvokeSynchronously(string method, IDictionary<string, object> arguments)
        {
            var scope = new ManagementScope(NamespacePath);
            scope.Connect();
            using (var managementClass = new ManagementClass(scope, new ManagementPath(SetClassName), null))
            {
                managementClass.Get();
                using (var instances = managementClass.GetInstances())
                {
                    ManagementObject instance = null;
                    foreach (ManagementObject candidate in instances)
                    {
                        instance = candidate;
                        break;
                    }

                    if (instance == null)
                    {
                        throw new InvalidOperationException("GB_WMIACPI_Set has no concrete instance.");
                    }

                    using (instance)
                    using (var input = instance.GetMethodParameters(method))
                    {
                        foreach (var argument in arguments)
                        {
                            input[argument.Key] = argument.Value;
                        }

                        instance.InvokeMethod(method, input, null);
                    }
                }
            }
        }

        private static object InvokeChargePolicySynchronously()
        {
            return InvokeGetSynchronously("GetChargePolicy");
        }

        private static object InvokeGetSynchronously(string method)
        {
            var scope = new ManagementScope(NamespacePath);
            scope.Connect();
            using (var managementClass = new ManagementClass(scope, new ManagementPath(GetClassName), null))
            {
                managementClass.Get();
                using (var instances = managementClass.GetInstances())
                {
                    ManagementObject instance = null;
                    foreach (ManagementObject candidate in instances)
                    {
                        instance = candidate;
                        break;
                    }

                    if (instance == null)
                    {
                        throw new InvalidOperationException("GB_WMIACPI_Get has no concrete instance.");
                    }

                    using (instance)
                    using (var output = instance.InvokeMethod(method, null, null))
                    {
                        return output == null ? null : output["Data"];
                    }
                }
            }
        }
    }
}
