using System.ComponentModel;

namespace ObservableView.Benchmark.TestData
{
    /// <summary>
    /// A list item with a group key (<see cref="Level"/>), a sort key (<see cref="Title"/>)
    /// and a property that affects neither (<see cref="IsFavorite"/>).
    /// </summary>
    public sealed class Shop : INotifyPropertyChanged
    {
        private string title;
        private bool isFavorite;

        public Shop(string title, string level)
        {
            this.title = title;
            this.Level = level;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Level { get; }

        public string Title
        {
            get => this.title;
            set
            {
                this.title = value;
                this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.Title)));
            }
        }

        public bool IsFavorite
        {
            get => this.isFavorite;
            set
            {
                this.isFavorite = value;
                this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.IsFavorite)));
            }
        }
    }
}
