using System;
using System.Collections.Generic;
using System.Linq;

namespace AorusControl.Tests
{
    internal static class Program
    {
        [STAThread]
        private static int Main()
        {
            try
            {
                System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
                TestAssert.Equal("AorusControl", typeof(AorusControl.Program).Assembly.GetName().Name);
                TestAssert.Equal(new Version(0, 1, 0, 0), typeof(AorusControl.Program).Assembly.GetName().Version);
                Console.WriteLine("PASS Baseline.AssemblyName");
                HardwareMappingsTests.RunAll();
                Console.WriteLine("PASS HardwareMappings.All");
                ControlCoordinatorTests.RunAll();
                Console.WriteLine("PASS ControlCoordinator.All");
                ReliabilityTests.RunAll();
                Console.WriteLine("PASS Reliability.All");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("FAIL TestRunner: " + exception);
                return 1;
            }
        }
    }

    internal static class TestAssert
    {
        internal static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    "Expected " + expected + ", actual " + actual + ".");
            }
        }

        internal static void True(bool value, string message)
        {
            if (!value)
            {
                throw new InvalidOperationException(message);
            }
        }

        internal static void SequenceEqual(byte[] expected, byte[] actual)
        {
            if (!expected.SequenceEqual(actual))
            {
                throw new InvalidOperationException("Byte sequences differ.");
            }
        }

        internal static void Throws<TException>(Action action) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }

            throw new InvalidOperationException("Expected " + typeof(TException).Name + ".");
        }
    }
}
