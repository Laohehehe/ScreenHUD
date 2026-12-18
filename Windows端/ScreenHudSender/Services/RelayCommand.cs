using System.Windows.Input;

namespace ScreenHudSender.Services;

/// <summary>最小 ICommand 包装（供托盘鼠标命令使用）。</summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action _action;

    public RelayCommand(Action action) => _action = action;

    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => _action();
}
