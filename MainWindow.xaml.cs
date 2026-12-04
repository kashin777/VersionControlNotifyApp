using Microsoft.UI.Xaml;
using System;
using System.IO;

namespace VersionControlNotifyApp;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }

        AppWindow.Resize(new Windows.Graphics.SizeInt32(900, 640));
        RootFrame.Navigate(typeof(MainPage));
    }
}
