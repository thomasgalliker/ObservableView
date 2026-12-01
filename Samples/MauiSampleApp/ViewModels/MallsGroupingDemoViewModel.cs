using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MauiSampleApp.Grouping;
using ObservableView;
using ObservableView.Searching.Operators;
using ObservableView.Sorting;
using ObservableViewSample.Model;
using ObservableViewSample.Service;

namespace MauiSampleApp.ViewModels
{
    /// <summary>
    /// Groups all malls by <see cref="Mall.Level"/> with an <see cref="ObservableView{T}"/>,
    /// searched and sorted client-side.
    /// </summary>
    public class MallsGroupingDemoViewModel : ObservableObject
    {
        private OrderDirection titleOrderDirection = OrderDirection.Ascending;
        private IRelayCommand? toggleSortOrderCommand;

        public MallsGroupingDemoViewModel(IMallManager mallManager)
        {
            this.Malls = new ObservableView<Mall>(mallManager.GetMalls())
            {
                GroupKey = m => m.Level,
                GroupKeyAlgorithm = new LevelGroupKeyAlgorithm()
            };
            this.Malls.AddOrderSpecification(m => m.Level, OrderDirection.Ascending);
            this.Malls.AddOrderSpecification(m => m.Title, this.titleOrderDirection);
            this.Malls.SearchSpecification.Add(m => m.Title, BinaryOperator.Contains);
            this.Malls.SearchSpecification.Add(m => m.Level, BinaryOperator.Contains);
        }

        public ObservableView<Mall> Malls { get; }

        public string SortOrderText => this.titleOrderDirection == OrderDirection.Ascending ? "A–Z" : "Z–A";

        public IRelayCommand ToggleSortOrderCommand =>
            this.toggleSortOrderCommand ??= new RelayCommand(() =>
            {
                this.titleOrderDirection = this.titleOrderDirection == OrderDirection.Ascending
                    ? OrderDirection.Descending
                    : OrderDirection.Ascending;

                // Replaces the existing order specification for Title; the groups stay ordered by Level.
                this.Malls.AddOrderSpecification(m => m.Title, this.titleOrderDirection);
                this.OnPropertyChanged(nameof(this.SortOrderText));
            });
    }
}
