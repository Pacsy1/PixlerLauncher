using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Pixler.App.Services;

namespace Pixler.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        LoadLogo();
    }

    private void LoadLogo()
    {
        // Resolve from DI when available (runtime). Design-time or tests may not have services.
        try
        {
            var branding = App.Services?.GetService<BrandingService>();
            if (branding?.Logo is not null)
            {
                LogoImage.Source = branding.Logo;
                Icon = new WindowIcon(branding.Logo);
                return;
            }
        }
        catch
        {
            // Fall through to no-logo state.
        }

        // No logo available - leave image empty; window will use default icon.
        LogoImage.IsVisible = false;
    }
}
