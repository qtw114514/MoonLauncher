using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.ViewModels
{
    // 执行期间 CanExecute 恒为 false，防止重复进入异步流程
    public sealed class AsyncRelayCommand : ICommand
    {
        private readonly Func<object, Task> _execute;
        private readonly Predicate<object> _canExecute;
        private readonly SynchronizationContext _context;
        private bool _isRunning;

        public AsyncRelayCommand(Func<Task> execute, Func<bool> canExecute)
            : this(execute == null ? (Func<object, Task>)null : parameter => execute(), canExecute == null ? (Predicate<object>)null : parameter => canExecute())
        {
        }

        public AsyncRelayCommand(Func<object, Task> execute, Predicate<object> canExecute)
        {
            if (execute == null)
            {
                throw new ArgumentNullException("execute");
            }

            _execute = execute;
            _canExecute = canExecute;
            _context = SynchronizationContext.Current;
        }

        public static Func<Exception, Task> UnhandledErrorHandler { get; set; }

        public event EventHandler CanExecuteChanged;

        public bool IsRunning
        {
            get { return _isRunning; }
        }

        public bool CanExecute(object parameter)
        {
            return !_isRunning && (_canExecute == null || _canExecute(parameter));
        }

        public async void Execute(object parameter)
        {
            if (!CanExecute(parameter))
            {
                return;
            }

            _isRunning = true;
            RaiseCanExecuteChanged();
            try
            {
                // CanExecuteChanged 的订阅者是 UI 控件，续体必须回到调用线程
                await _execute(parameter);
            }
            catch (Exception ex)
            {
                Log.Error("async command failed: " + ex);
                Debug.WriteLine("AsyncRelayCommand.Execute failed: " + ex);
                var errorHandler = UnhandledErrorHandler;
                if (errorHandler != null)
                {
                    try
                    {
                        await errorHandler(ex);
                    }
                    catch (Exception handlerEx)
                    {
                        Log.Warn("show async command error failed: " + handlerEx.Message);
                    }
                }
            }
            finally
            {
                _isRunning = false;
                RaiseCanExecuteChanged();
            }
        }

        public void RaiseCanExecuteChanged()
        {
            if (_context != null && !ReferenceEquals(SynchronizationContext.Current, _context))
            {
                _context.Post(state => RaiseCanExecuteChangedCore(), null);
                return;
            }

            RaiseCanExecuteChangedCore();
        }

        private void RaiseCanExecuteChangedCore()
        {
            var handler = CanExecuteChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
