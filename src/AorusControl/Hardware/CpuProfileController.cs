using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AorusControl.Hardware
{
    internal sealed class CpuOcProbeResult
    {
        internal CpuOcProbeResult(bool accepted, string error, string sha256)
        {
            AcceptedContract = accepted;
            Error = error;
            Sha256 = sha256;
        }

        internal bool AcceptedContract { get; private set; }
        internal string Error { get; private set; }
        internal string Sha256 { get; private set; }

        internal static CpuOcProbeResult Accepted()
        {
            return new CpuOcProbeResult(true, null, CpuProfileController.ExpectedSha256);
        }

        internal static CpuOcProbeResult Unsupported(string error)
        {
            return new CpuOcProbeResult(false, error, null);
        }
    }

    internal sealed class CpuOcContractFacts
    {
        internal string SimpleName { get; set; }
        internal string FileVersion { get; set; }
        internal string ProductVersion { get; set; }
        internal string AssemblyVersion { get; set; }
        internal string Sha256 { get; set; }
        internal bool ReflectionOnly { get; set; }
        internal bool HasPublicCpuType { get; set; }
        internal bool HasPublicParameterlessConstructor { get; set; }
        internal int DeclaredPublicInstanceOcCount { get; set; }
        internal bool OcReturnsVoid { get; set; }
        internal bool OcParameterIsRefString { get; set; }
        internal bool OcParameterIsOut { get; set; }

        internal static CpuOcContractFacts Approved()
        {
            return new CpuOcContractFacts
            {
                SimpleName = "CPUOC",
                FileVersion = "25.08.07.01",
                ProductVersion = "25.08.07.01",
                AssemblyVersion = "1.0.0.0",
                Sha256 = CpuProfileController.ExpectedSha256,
                ReflectionOnly = true,
                HasPublicCpuType = true,
                HasPublicParameterlessConstructor = true,
                DeclaredPublicInstanceOcCount = 1,
                OcReturnsVoid = true,
                OcParameterIsRefString = true,
                OcParameterIsOut = false
            };
        }

        internal CpuOcContractFacts Copy()
        {
            return (CpuOcContractFacts)MemberwiseClone();
        }
    }

    internal static class CpuProfileController
    {
        internal const string InstalledPath = @"C:\Program Files\GIGABYTE\Control Center\Lib\GBT_Notebook\CPUOC.dll";
        internal const string ExpectedSha256 = "79bcdb7568d1b0bc40fe78c8faf449506e32bf415b0532d42b544723a02f4c20";
        private const string ExpectedVersion = "25.08.07.01";
        private static readonly SemaphoreSlim RuntimeGate = new SemaphoreSlim(1, 1);

        internal static CpuOcProbeResult ProbeInstalledContract()
        {
            if (!File.Exists(InstalledPath))
            {
                return CpuOcProbeResult.Unsupported("CPUOC.dll was not found at the approved GCC path.");
            }

            try
            {
                var bytes = File.ReadAllBytes(InstalledPath);
                var sha256 = ComputeSha256(bytes);
                var versionInfo = FileVersionInfo.GetVersionInfo(InstalledPath);
                var assemblyName = AssemblyName.GetAssemblyName(InstalledPath);
                var assembly = Assembly.ReflectionOnlyLoad(bytes);
                var facts = GetFacts(assembly, assemblyName, versionInfo, sha256);
                return ValidateContractFacts(facts);
            }
            catch (Exception exception)
            {
                return CpuOcProbeResult.Unsupported(exception.GetBaseException().Message);
            }
        }

        internal static CpuOcProbeResult ValidateContractFacts(CpuOcContractFacts facts)
        {
            if (facts == null || !string.Equals(facts.SimpleName, "CPUOC", StringComparison.Ordinal) ||
                !string.Equals(facts.FileVersion, ExpectedVersion, StringComparison.Ordinal) ||
                !string.Equals(facts.ProductVersion, ExpectedVersion, StringComparison.Ordinal) ||
                !string.Equals(facts.AssemblyVersion, "1.0.0.0", StringComparison.Ordinal) ||
                !string.Equals(facts.Sha256, ExpectedSha256, StringComparison.OrdinalIgnoreCase) || !facts.ReflectionOnly ||
                !facts.HasPublicCpuType || !facts.HasPublicParameterlessConstructor || facts.DeclaredPublicInstanceOcCount != 1 ||
                !facts.OcReturnsVoid || !facts.OcParameterIsRefString || facts.OcParameterIsOut)
            {
                return CpuOcProbeResult.Unsupported("CPUOC.dll does not match the approved read-only contract.");
            }

            return new CpuOcProbeResult(true, null, facts.Sha256);
        }

        internal static bool Apply(
            string target,
            Func<CpuOcContractFacts> probe,
            Func<object> loader,
            Func<object, object[], Task> invoke,
            TimeSpan deadline)
        {
            if (!IsAllowedTarget(target) || probe == null || loader == null || invoke == null || deadline <= TimeSpan.Zero)
            {
                return false;
            }

            RuntimeGate.Wait();
            var releaseGate = true;
            try
            {
                var facts = probe();
                if (!ValidateContractFacts(facts).AcceptedContract)
                {
                    return false;
                }

                var instance = loader();
                if (instance == null)
                {
                    return false;
                }

                var invocation = invoke(instance, new object[] { target });
                if (invocation == null)
                {
                    return false;
                }

                if (!invocation.Wait(deadline))
                {
                    releaseGate = false;
                    _ = invocation.ContinueWith(
                        completedTask =>
                        {
                            try
                            {
                                completedTask.GetAwaiter().GetResult();
                            }
                            catch
                            {
                            }

                            RuntimeGate.Release();
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                    return false;
                }

                return !invocation.IsFaulted && !invocation.IsCanceled;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (releaseGate)
                {
                    RuntimeGate.Release();
                }
            }
        }

        internal static bool ApplyInstalled(string target, TimeSpan deadline)
        {
            return Apply(
                target,
                () =>
                {
                    var result = ProbeInstalledContract();
                    return result.AcceptedContract ? CpuOcContractFacts.Approved() : null;
                },
                () =>
                {
                    var assembly = Assembly.LoadFrom(InstalledPath);
                    var cpuType = assembly.GetType("CPUOC.CPU", true, false);
                    return Activator.CreateInstance(cpuType);
                },
                (instance, arguments) => Task.Run(() =>
                {
                    var method = instance.GetType().GetMethod("OC", BindingFlags.Public | BindingFlags.Instance);
                    if (method == null)
                    {
                        throw new MissingMethodException("CPUOC.CPU.OC");
                    }

                    method.Invoke(instance, arguments);
                }),
                deadline);
        }

        internal static async Task WaitForIdleAsync()
        {
            await RuntimeGate.WaitAsync().ConfigureAwait(false);
            RuntimeGate.Release();
        }

        private static bool IsAllowedTarget(string target)
        {
            return string.Equals(target, "six", StringComparison.Ordinal) ||
                string.Equals(target, "three", StringComparison.Ordinal) ||
                string.Equals(target, "two", StringComparison.Ordinal) ||
                string.Equals(target, "dc", StringComparison.Ordinal);
        }

        private static CpuOcContractFacts GetFacts(Assembly assembly, AssemblyName assemblyName, FileVersionInfo versionInfo, string sha256)
        {
            var cpuType = assembly.GetType("CPUOC.CPU", false, false);
            if (cpuType == null)
            {
                return new CpuOcContractFacts
                {
                    SimpleName = assemblyName.Name,
                    FileVersion = versionInfo.FileVersion,
                    ProductVersion = versionInfo.ProductVersion,
                    AssemblyVersion = assemblyName.Version == null ? null : assemblyName.Version.ToString(),
                    Sha256 = sha256,
                    ReflectionOnly = assembly.ReflectionOnly
                };
            }

            var constructors = cpuType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
            var methods = cpuType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            var oc = methods.SingleOrDefault(method => method.Name == "OC");
            var parameters = oc == null ? new ParameterInfo[0] : oc.GetParameters();
            return new CpuOcContractFacts
            {
                SimpleName = assemblyName.Name,
                FileVersion = versionInfo.FileVersion,
                ProductVersion = versionInfo.ProductVersion,
                AssemblyVersion = assemblyName.Version == null ? null : assemblyName.Version.ToString(),
                Sha256 = sha256,
                ReflectionOnly = assembly.ReflectionOnly,
                HasPublicCpuType = cpuType != null && cpuType.IsPublic,
                HasPublicParameterlessConstructor = constructors.Count(constructor => constructor.GetParameters().Length == 0) == 1,
                DeclaredPublicInstanceOcCount = methods.Count(method => method.Name == "OC"),
                OcReturnsVoid = oc != null && string.Equals(oc.ReturnType.FullName, "System.Void", StringComparison.Ordinal),
                OcParameterIsRefString = parameters.Length == 1 && parameters[0].ParameterType.IsByRef && parameters[0].ParameterType.GetElementType() != null && string.Equals(parameters[0].ParameterType.GetElementType().FullName, "System.String", StringComparison.Ordinal),
                OcParameterIsOut = parameters.Length == 1 && parameters[0].IsOut
            };
        }

        private static string ComputeSha256(byte[] bytes)
        {
            using (var hasher = SHA256.Create())
            {
                return string.Concat(hasher.ComputeHash(bytes).Select(value => value.ToString("x2")));
            }
        }
    }
}
