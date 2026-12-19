using System;
using System.IO;
using System.Windows.Forms;

namespace AorusControl
{
    // Load once at startup so hardware operations and UI events use the same language.
    internal static class UiLanguage
    {
        internal static bool UseEnglish { get; set; }
        private static string choice = "auto";
        internal static string Pick(string ru, string en) => UseEnglish ? en : ru;

        internal static bool Resolve(string value, string windowsLanguage)
        {
            return value == "en" || (value != "ru" &&
                !string.Equals(windowsLanguage, "ru", StringComparison.OrdinalIgnoreCase));
        }

        internal static void Load(string directory, string windowsLanguage)
        {
            choice = "auto";
            try
            {
                var file = new FileInfo(Path.Combine(directory, "language.txt"));
                if (file.Exists && file.Length <= 32)
                {
                    var value = File.ReadAllText(file.FullName).Trim();
                    if (value == "en" || value == "ru") choice = value;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            UseEnglish = Resolve(choice, windowsLanguage);
        }

        internal static void Save(string directory, string value)
        {
            if (value != "auto" && value != "ru" && value != "en")
                throw new ArgumentException(nameof(value));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "language.txt"), value);
            choice = value;
        }

        internal static ToolStripMenuItem Menu(bool dryRun)
        {
            var menu = new ToolStripMenuItem("Язык / Language") { Enabled = !dryRun };
            foreach (var value in new[] { "auto", "ru", "en" })
            {
                var item = new ToolStripMenuItem(value == "ru" ? "Русский" :
                    value == "en" ? "English" : Pick("Авто (Windows)", "Auto (Windows)"));
                item.Checked = choice == value;
                item.Click += (sender, args) =>
                {
                    if (dryRun || item.Checked) return;
                    try
                    {
                        Save(new SettingsStore().DirectoryPath, value);
                        foreach (ToolStripMenuItem other in menu.DropDownItems)
                            other.Checked = other == item;
                        MessageBox.Show(Pick("Язык изменится при следующем запуске.",
                            "The language will change on next launch."), "AORUS Control");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(Pick("Язык не сохранён: ", "Language not saved: ") + ex.Message,
                            "AORUS Control", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
                menu.DropDownItems.Add(item);
            }
            return menu;
        }
    }
}
