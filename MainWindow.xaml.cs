using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.IO;

namespace VersionControlNotifyApp;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        UpdateLocalizedTitle();
        App.Current.LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;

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

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e)
    {
        UpdateLocalizedTitle();
    }

    private void UpdateLocalizedTitle()
    {
        string appTitle = App.Current.LocalizationService.GetString("AppTitle");
        Title = appTitle;
        AppTitleBar.Title = appTitle;
    }

    public Frame MainFrame => RootFrame;
}
