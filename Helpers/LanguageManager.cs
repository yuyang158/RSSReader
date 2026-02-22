using System;
using System.Linq;
using System.Windows;

namespace RSSReader.Helpers
{
    public static class LanguageManager
    {
        public static event EventHandler? LanguageChanged;

        public static void SetLanguage(string cultureCode)
        {
            var dict = new ResourceDictionary();
            switch (cultureCode)
            {
                case "en-US":
                    dict.Source = new Uri("/Resources/Languages/en-US.xaml", UriKind.Relative);
                    break;
                case "zh-CN":
                default:
                    dict.Source = new Uri("/Resources/Languages/zh-CN.xaml", UriKind.Relative);
                    break;
            }

            // Find if we already have a language dictionary loaded and remove it
            var oldDict = System.Windows.Application.Current.Resources.MergedDictionaries
                .FirstOrDefault(d => d.Source != null && d.Source.OriginalString.Contains("Resources/Languages/"));

            if (oldDict != null)
            {
                System.Windows.Application.Current.Resources.MergedDictionaries.Remove(oldDict);
            }

            System.Windows.Application.Current.Resources.MergedDictionaries.Add(dict);
            
            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }

        public static string GetString(string key)
        {
             return System.Windows.Application.Current.TryFindResource(key) as string ?? key;
        }
    }
}
