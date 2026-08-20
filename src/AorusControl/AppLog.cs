using System;
using System.Globalization;
using System.IO;

namespace AorusControl
{
    internal sealed class AppLog
    {
        internal const long DefaultMaximumBytes = 1024L * 1024L;

        private static readonly object Sync = new object();
        private readonly string _directoryPath;
        private readonly long _maximumBytes;

        internal AppLog()
            : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AorusControl"), DefaultMaximumBytes)
        {
        }

        internal AppLog(string directoryPath, long maximumBytes)
        {
            _directoryPath = directoryPath;
            _maximumBytes = maximumBytes;
        }

        internal string CurrentPath
        {
            get { return Path.Combine(_directoryPath, "aorus-control.log"); }
        }

        internal string PreviousPath
        {
            get { return Path.Combine(_directoryPath, "aorus-control.previous.log"); }
        }

        internal bool TryWrite(string operation, string detail, TimeSpan duration, int? errorCode, out string error)
        {
            error = null;
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(_directoryPath);
                    if (File.Exists(CurrentPath) && new FileInfo(CurrentPath).Length >= _maximumBytes)
                    {
                        if (File.Exists(PreviousPath))
                        {
                            File.Delete(PreviousPath);
                        }

                        File.Move(CurrentPath, PreviousPath);
                    }

                    var line = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:O}\t{1}\t{2}\t{3}ms\t{4}",
                        DateTime.UtcNow,
                        operation ?? "unknown",
                        detail ?? "",
                        (long)duration.TotalMilliseconds,
                        errorCode.HasValue ? errorCode.Value.ToString(CultureInfo.InvariantCulture) : "ok");
                    File.AppendAllText(CurrentPath, line + Environment.NewLine);
                }

                return true;
            }
            catch (Exception exception)
            {
                error = exception.GetBaseException().Message;
                return false;
            }
        }
    }
}
