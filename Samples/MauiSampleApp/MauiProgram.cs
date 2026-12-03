using MauiSampleApp.ViewModels;
using MauiSampleApp.Views;
using Microsoft.Extensions.Logging;
using ObservableViewSample.Service;
using ObservableViewSample.ViewModel;
using Superdev.Maui;
using Superdev.Maui.Navigation;

namespace MauiSampleApp
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .UseSuperdevMaui()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

            builder.Services.AddLogging(b =>
            {
                b.ClearProviders();
                b.SetMinimumLevel(LogLevel.Trace);
                b.AddDebug();
            });

            builder.Services.AddSingleton<IMallManager, MallManager>();

            builder.Services.RegisterForNavigation<MainPage, MainViewModel>();
            builder.Services.RegisterForNavigation<MallsDemoPage, MallsViewModel>();
            builder.Services.RegisterForNavigation<MallsGroupingDemoPage, MallsGroupingDemoViewModel>();
            builder.Services.RegisterForNavigation<MallsPagingDemoPage, MallsPagingDemoViewModel>();

            return builder.Build();
        }
    }
}
