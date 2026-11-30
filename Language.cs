using System.Globalization;
using Microsoft.Win32;

namespace RightPanel
{
    internal static class L
    {
        private const string KeyPath = @"Software\RightPanel";
        private static volatile bool english = Load();
        internal static bool English { get { return english; } }

        internal static string Text(string russian, string englishText)
        {
            return English ? englishText : russian;
        }

        private static bool Load()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    string value = key == null ? null : key.GetValue("Language") as string;
                    if (value == "en" || value == "ru") return value == "en";
                }
            }
            catch (System.Security.SecurityException) { }
            catch (System.UnauthorizedAccessException) { }
            catch (System.IO.IOException) { }

            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ru";
        }

        internal static void Save(bool useEnglish)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
                key.SetValue("Language", useEnglish ? "en" : "ru", RegistryValueKind.String);
            english = useEnglish;
        }
    }
}
