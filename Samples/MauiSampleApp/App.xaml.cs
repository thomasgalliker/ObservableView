using MauiSampleApp.Views;
using Superdev.Maui.Navigation;

namespace MauiSampleApp
{
    public partial class App : Application
    {
        public App()
        {
            this.InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var mainPage = IPageResolver.Current.ResolvePage(nameof(MainPage));
            return new Window(new NavigationPage(mainPage));
        }
    }
}
