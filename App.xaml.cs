using System.Configuration;
using System.Data;
using System.Windows;
using RSSReader.Helpers;

namespace RSSReader;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application {
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        LanguageManager.SetLanguage("zh-CN");
    }
}
