using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace AorusControl
{
    // Drain both pipes concurrently. Waiting for EOF synchronously would defeat the time limit.
    internal static class ProcessOutput
    {
        internal static string Read(Process process, int milliseconds, out string stderr)
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            var text = Read(output, errors, process.WaitForExit, process.Kill, milliseconds);
            stderr = text == null ? null : errors.Result;
            return text;
        }

        internal static string Read(Task<string> output, Task<string> errors, Func<int, bool> wait, Action stop, int milliseconds)
        {
            var elapsed = Stopwatch.StartNew();
            if (!wait(milliseconds))
            {
                try { stop(); } catch { }
                return null;
            }
            var remaining = (int)Math.Max(0, milliseconds - elapsed.ElapsedMilliseconds);
            return Task.WaitAll(new Task[] { output, errors }, remaining) ? output.Result : null;
        }
    }
}
