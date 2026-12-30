using System.Windows.Input;

namespace KreatonSqlCommander;

/// <summary>All commands with their keyboard shortcuts. The main window sends them to the open tab.</summary>
public static class Cmd
{
    static RoutedUICommand Make(string text, string name, params (Key, ModifierKeys)[] keys) =>
        new(text, name, typeof(Cmd), new InputGestureCollection(keys.Select(k => new KeyGesture(k.Item1, k.Item2)).ToList()));
    const ModifierKeys C = ModifierKeys.Control, S = ModifierKeys.Shift, A = ModifierKeys.Alt, N = ModifierKeys.None;

    public static readonly RoutedUICommand
        NewQuery = Make("New query", nameof(NewQuery), (Key.N, C)),
        Open = Make("Open…", nameof(Open), (Key.O, C)),
        Save = Make("Save", nameof(Save), (Key.S, C)),
        SaveAs = Make("Save as…", nameof(SaveAs)),
        CloseTab = Make("Close tab", nameof(CloseTab), (Key.W, C)),
        Run = Make("Run", nameof(Run), (Key.F5, N)),
        RunCurrent = Make("Run statement at caret", nameof(RunCurrent), (Key.Enter, C)),
        Stop = Make("Stop", nameof(Stop), (Key.F5, S)),
        Explain = Make("Show query plan", nameof(Explain), (Key.L, C)),
        Suggest = Make("Suggestions", nameof(Suggest), (Key.Space, C)),
        ClaudeComplete = Make("Continue SQL with Claude", nameof(ClaudeComplete), (Key.Space, C | A)),
        Comment = Make("Comment lines on or off", nameof(Comment), (Key.OemQuestion, C), (Key.Divide, C)),
        Upper = Make("Keywords in upper case", nameof(Upper), (Key.U, C | S)),
        Export = Make("Export result…", nameof(Export), (Key.E, C)),
        SaveData = Make("Save data changes", nameof(SaveData), (Key.S, C | S)),
        Commit = Make("Commit", nameof(Commit)),
        Rollback = Make("Roll back", nameof(Rollback)),
        Builder = Make("Query builder", nameof(Builder), (Key.Q, C | S)),
        Import = Make("Import CSV as new table…", nameof(Import), (Key.I, C | S)),
        Help = Make("Help for word at caret", nameof(Help), (Key.F1, N)),
        Explorer = Make("Explorer", nameof(Explorer), (Key.D1, A)),
        HelpPanel = Make("SQL help", nameof(HelpPanel), (Key.D2, A)),
        ClaudePanel = Make("Claude", nameof(ClaudePanel), (Key.D3, A)),
        AskExplain = Make("Explain this SQL", nameof(AskExplain)),
        AskFix = Make("Fix the last error", nameof(AskFix)),
        AskOptimize = Make("Make this SQL faster", nameof(AskOptimize));

    public static readonly RoutedUICommand[] ForDocument =
        [Save, SaveAs, Run, RunCurrent, Stop, Explain, Suggest, ClaudeComplete, Comment, Upper, Export, SaveData, Commit, Rollback, AskExplain, AskFix, AskOptimize];
}
