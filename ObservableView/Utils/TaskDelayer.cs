using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace ObservableView.Utils
{
    public class TaskDelayer
    {
        private CancellationTokenSource throttleCts = new CancellationTokenSource();

        /// <summary>
        ///     Runs the given <paramref name="action" /> in a background thread with a sliding <paramref name="delay" />.
        /// </summary>
        public Task RunWithDelay(TimeSpan delay, Action action)
        {
            return this.RunWithDelay(delay, () =>
            {
                action();
                return Task.CompletedTask;
            });
        }

        /// <summary>
        ///     Runs the given <paramref name="task" /> in a background thread with a sliding <paramref name="delay" />.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="delay">Sliding delay.</param>
        /// <param name="task">The task to be executed after delay.</param>
        /// <param name="defaultValue">The default value to be returned in case of a cancellation</param>
        /// <returns></returns>
        public Task<T> RunWithDelay<T>(TimeSpan delay, Func<Task<T>> task, Func<T> defaultValue)
        {
            var tcs = new TaskCompletionSource<T>();

            Task.Factory.StartNew(async () =>
            {
                try
                {
                    Interlocked.Exchange(ref this.throttleCts, new CancellationTokenSource()).Cancel();

                    Debug.WriteLine($"RunWithDelay {delay} starts now");
                    await Task.Delay(delay, this.throttleCts.Token)
                        .ContinueWith(async ct =>
                            {
                                try
                                {
                                    var result = await task().ConfigureAwait(false);
                                    tcs.TrySetResult(result);
                                }
                                catch (Exception ex)
                                {
                                    tcs.TrySetException(ex);
                                }
                            },
                            CancellationToken.None,
                            TaskContinuationOptions.OnlyOnRanToCompletion,
                            TaskScheduler.Default);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"RunWithDelay failed with exception: {ex}");
                    tcs.TrySetResult(defaultValue());
                }
            }).ConfigureAwait(false);

            return tcs.Task;
        }

        /// <summary>
        ///     Runs the given <paramref name="task" /> with a sliding <paramref name="delay" />.
        ///     The <paramref name="task" /> starts on the caller's <see cref="SynchronizationContext" /> (e.g. the UI thread)
        ///     if there is one, otherwise on the thread pool.
        /// </summary>
        /// <param name="delay">Sliding delay.</param>
        /// <param name="task">The task to be executed after delay.</param>
        public async Task RunWithDelay(TimeSpan delay, Func<Task> task)
        {
            // Captured before the first await, i.e. still on the caller's thread.
            var taskScheduler = SynchronizationContext.Current != null
                ? TaskScheduler.FromCurrentSynchronizationContext()
                : TaskScheduler.Default;

            try
            {
                Interlocked.Exchange(ref this.throttleCts, new CancellationTokenSource()).Cancel();

                Debug.WriteLine($"RunWithDelay {delay} starts now");
                await Task.Delay(delay, this.throttleCts.Token)
                    .ContinueWith(_ => task(),
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnRanToCompletion,
                        taskScheduler)
                    .Unwrap()
                    .ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                // Ignore TaskCanceledException
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"RunWithDelay failed with exception: {ex}");
                throw;
            }
        }

        public void Cancel()
        {
            this.throttleCts.Cancel();
        }
    }
}