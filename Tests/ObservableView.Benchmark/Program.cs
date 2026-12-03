using BenchmarkDotNet.Running;

namespace ObservableView.Benchmark
{
    public static class Program
    {
        public static void Main(string[] args)
        {
            if (args.Contains(UpdateReport.Argument))
            {
                UpdateReport.Print();
                return;
            }

            BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
            Console.WriteLine("Press any key to continue");
            Console.ReadLine();
        }
    }
}
