using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MauiSampleApp.Grouping;
using ObservableView;
using ObservableView.Sorting;
using ObservableViewSample.Model;
using ObservableViewSample.Service;
using Paging;
using Paging.MAUI;
using Superdev.Maui.Navigation;
using Superdev.Maui.Utils;

namespace MauiSampleApp.ViewModels
{
    /// <summary>
    /// Loads malls page by page (Paging.MAUI infinite scrolling) and groups them by <see cref="Mall.Level"/>
    /// with an <see cref="ObservableView{T}"/> on top of the paged collection.
    /// Search and sort are done server-side (only part of the data is loaded) and reload from the first page.
    /// </summary>
    public class MallsPagingDemoViewModel : ObservableObject, INavigatedTo
    {
        private const int PageSize = 20;
        private static readonly TimeSpan SimulatedServerLatency = TimeSpan.FromMilliseconds(800);
        private static readonly TimeSpan SearchInputDelay = TimeSpan.FromMilliseconds(500);

        private readonly IReadOnlyList<Mall> serverMalls;
        private readonly InfiniteScrollCollection<Mall> infiniteScrollCollection;
        private readonly TaskDelayer searchTextThrottle = new TaskDelayer();
        private OrderDirection titleOrderDirection = OrderDirection.Ascending;
        private string? searchText;
        private IAsyncRelayCommand? toggleSortOrderCommand;

        public MallsPagingDemoViewModel(IMallManager mallManager)
        {
            this.serverMalls = mallManager.GetMalls().ToList();

            var pagingInfo = new PagingInfo
            {
                CurrentPage = 1,
                ItemsPerPage = PageSize
            };

            this.infiniteScrollCollection = new InfiniteScrollCollection<Mall>(pagingInfo)
                .WithPageLoader(this.LoadMallsPageAsync)
                .OnPaginationSetChanged(() => this.OnPropertyChanged(nameof(this.TotalCount)));

            // The client-side ordering matches the server's, so items of later pages land in the right place.
            this.Malls = new ObservableView<Mall>(this.infiniteScrollCollection)
            {
                GroupKey = m => m.Level,
                GroupKeyAlgorithm = new LevelGroupKeyAlgorithm()
            };
            this.Malls.AddOrderSpecification(m => m.Level, OrderDirection.Ascending);
            this.Malls.AddOrderSpecification(m => m.Title, this.titleOrderDirection);
        }

        public ObservableView<Mall> Malls { get; }

        /// <summary>
        /// The number of malls matching the search on the server.
        /// </summary>
        public int TotalCount => this.infiniteScrollCollection.PaginationSet?.TotalCount ?? 0;

        public string? SearchText
        {
            get => this.searchText;
            set
            {
                if (this.SetProperty(ref this.searchText, value))
                {
                    this.infiniteScrollCollection.PagingInfo.Search = value;

                    // Superdev's TaskDelayer runs the reload on the UI thread, where the bound collections must change.
                    _ = this.searchTextThrottle.RunWithDelay(SearchInputDelay, () => this.infiniteScrollCollection.RefreshAsync());
                }
            }
        }

        public string SortOrderText => this.titleOrderDirection == OrderDirection.Ascending ? "A–Z" : "Z–A";

        public IAsyncRelayCommand ToggleSortOrderCommand =>
            this.toggleSortOrderCommand ??= new AsyncRelayCommand(async () =>
            {
                this.titleOrderDirection = this.titleOrderDirection == OrderDirection.Ascending
                    ? OrderDirection.Descending
                    : OrderDirection.Ascending;

                this.Malls.AddOrderSpecification(m => m.Title, this.titleOrderDirection);
                this.OnPropertyChanged(nameof(this.SortOrderText));

                await this.infiniteScrollCollection.RefreshAsync();
            });

        public Task NavigatedToAsync()
        {
            return this.infiniteScrollCollection.InitializeAsync();
        }

        /// <summary>
        /// Simulates the server: filters by <see cref="PagingInfo.Search"/>, sorts by level and title, returns one page.
        /// </summary>
        private async Task<PaginationSet<Mall>> LoadMallsPageAsync(PagingInfo pagingInfo)
        {
            await Task.Delay(SimulatedServerLatency);

            var search = pagingInfo.Search;
            var matchingMalls = this.serverMalls
                .Where(m => string.IsNullOrWhiteSpace(search) ||
                            m.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            m.Level.Contains(search, StringComparison.OrdinalIgnoreCase));

            var orderedMalls = this.titleOrderDirection == OrderDirection.Ascending
                ? matchingMalls.OrderBy(m => m.Level).ThenBy(m => m.Title)
                : matchingMalls.OrderBy(m => m.Level).ThenByDescending(m => m.Title);

            var filteredMalls = orderedMalls.ToList();
            var items = filteredMalls
                .Skip((pagingInfo.CurrentPage - 1) * PageSize)
                .Take(PageSize)
                .ToList();

            return new PaginationSet<Mall>(pagingInfo, items, totalCount: filteredMalls.Count, totalCountUnfiltered: this.serverMalls.Count);
        }
    }
}
