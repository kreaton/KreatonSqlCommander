using System.Windows.Controls;
using System.Windows.Input;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Views;

/// <summary>Content of a tab in the main window.</summary>
public abstract class DocumentView : UserControl
{
    public string Title { get; protected set; } = "";
    public string IconKind { get; protected set; } = "file";
    public bool IsDirty { get; protected set; }
    public LiveConnection? Connection { get; protected set; }
    public string Database { get; protected set; } = "";
    public DbKind Kind => Connection?.Profile.Kind ?? LastKind;
    protected DbKind LastKind;
    /// <summary>Text on the right side of the status bar.</summary>
    public string Status { get; protected set; } = "";

    public event Action? Changed;
    protected void OnChanged() => Changed?.Invoke();

    public abstract bool CanRun(ICommand command);
    public abstract void RunCommand(ICommand command);
    public virtual Task<bool> CanCloseAsync() => Task.FromResult(true);
    public virtual Task CloseAsync() => Task.CompletedTask;
    public virtual void FocusContent() => Focus();
}
