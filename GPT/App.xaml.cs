using System.IO;
using System.Windows;
using CefSharp;
using CefSharp.Wpf;

namespace GPT;

public partial class App : Application
{
    private bool _cefInitialized;

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            string dataDirectory = @"D:\GPTLocalAgentData";
            string cacheDirectory = Path.Combine(dataDirectory, "CefCache");
            Directory.CreateDirectory(cacheDirectory);

            var settings = new CefSettings
            {
                CachePath = cacheDirectory,
                Locale = "zh-CN",
                LogFile = Path.Combine(dataDirectory, "cef.log")
            };

            _cefInitialized = Cef.Initialize(settings);
            if (!_cefInitialized)
            {
                MessageBox.Show("Chromium 浏览器内核初始化失败。请检查运行库和程序文件是否完整。",
                    "浏览器初始化失败", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(-1);
                return;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Chromium 浏览器内核启动失败：\n" + ex.Message,
                "浏览器初始化失败", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
            return;
        }

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_cefInitialized)
        {
            Cef.Shutdown();
            _cefInitialized = false;
        }

        base.OnExit(e);
    }
}
