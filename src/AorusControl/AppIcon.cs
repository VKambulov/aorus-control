using System.Drawing;
using System.Reflection;

namespace AorusControl
{
    internal static class AppIcon
    {
        private const string ResourceName = "AorusControl.app.ico";

        internal static Icon Load()
        {
            return Load(0);
        }

        internal static Icon Load(int size)
        {
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
            if (stream == null)
            {
                return null;
            }

            using (stream)
            {
                return size > 0 ? new Icon(stream, size, size) : new Icon(stream);
            }
        }
    }
}
