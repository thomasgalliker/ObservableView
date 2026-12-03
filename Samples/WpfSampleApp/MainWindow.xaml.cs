using System.Windows;
using ObservableViewSample.Service;
using ObservableViewSample.ViewModel;

namespace WpfSampleApp
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            this.InitializeComponent();
            this.DataContext = new MallsViewModel(new MallManager());
        }
    }
}