using CommunityToolkit.Mvvm.Input;
using MauiSampleApp.Views;
using Superdev.Maui.Navigation;

namespace MauiSampleApp.ViewModels
{
    public class MainViewModel
    {
        private readonly INavigationService navigationService;

        private IAsyncRelayCommand? navigateToMallsDemoPageCommand;
        private IAsyncRelayCommand? navigateToMallsGroupingDemoPageCommand;
        private IAsyncRelayCommand? navigateToMallsPagingDemoPageCommand;

        public MainViewModel(INavigationService navigationService)
        {
            this.navigationService = navigationService;
        }

        public IAsyncRelayCommand NavigateToMallsDemoPageCommand =>
            this.navigateToMallsDemoPageCommand ??= new AsyncRelayCommand(() => this.navigationService.PushAsync(nameof(MallsDemoPage)));

        public IAsyncRelayCommand NavigateToMallsGroupingDemoPageCommand =>
            this.navigateToMallsGroupingDemoPageCommand ??= new AsyncRelayCommand(() => this.navigationService.PushAsync(nameof(MallsGroupingDemoPage)));

        public IAsyncRelayCommand NavigateToMallsPagingDemoPageCommand =>
            this.navigateToMallsPagingDemoPageCommand ??= new AsyncRelayCommand(() => this.navigationService.PushAsync(nameof(MallsPagingDemoPage)));
    }
}
