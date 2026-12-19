using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace SSA.App.Services;

public enum DialogKind { Normal, Danger }

/// <summary>A button in an in-app dialog. Result is what ShowAsync returns when it is pressed.</summary>
public sealed record DialogButton(string Text, string Result, bool Primary = false, bool Danger = false);

/// <summary>An in-window modal dialog (drawn over the page, not a separate window).</summary>
public sealed partial class DialogViewModel : ObservableObject
{
    readonly TaskCompletionSource<string?> done = new();
    public string Title { get; init; } = "";
    public string Message { get; init; } = "";
    public string Icon { get; init; } = "info";
    public DialogKind Kind { get; init; }
    /// <summary>Optional extra content (e.g. a form view model with its own template).</summary>
    public object? Body { get; init; }
    public IReadOnlyList<DialogButton> Buttons { get; init; } = [];
    /// <summary>Called before closing with a result; return false to keep the dialog open (validation).</summary>
    public Func<string, bool>? CanClose { get; init; }
    public Task<string?> Result => done.Task;

    [RelayCommand]
    void Close(string? result)
    {
        if (result != null && CanClose != null && !CanClose(result)) return;
        done.TrySetResult(result);
    }
}

public sealed partial class DialogService(Window owner) : ObservableObject
{
    [ObservableProperty] DialogViewModel? current;

    public async Task<string?> ShowAsync(DialogViewModel dialog)
    {
        while (Current != null) await Current.Result; // one at a time
        Current = dialog;
        try { return await dialog.Result; }
        finally { Current = null; }
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText, bool danger = false)
    {
        var result = await ShowAsync(new DialogViewModel
        {
            Title = title,
            Message = message,
            Kind = danger ? DialogKind.Danger : DialogKind.Normal,
            Icon = danger ? "alert-triangle" : "info",
            Buttons = [new("إلغاء", "cancel"), new(confirmText, "ok", Primary: !danger, Danger: danger)],
        });
        return result == "ok";
    }

    public Task AlertAsync(string title, string message, bool danger = false) => ShowAsync(new DialogViewModel
    {
        Title = title,
        Message = message,
        Kind = danger ? DialogKind.Danger : DialogKind.Normal,
        Icon = danger ? "alert-circle" : "info",
        Buttons = [new("حسناً", "ok", Primary: true)],
    });

    public string? SaveExcel(string suggestedName)
    {
        var d = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = suggestedName, AddExtension = true };
        return d.ShowDialog(owner) == true ? d.FileName : null;
    }

    public string? OpenExcel()
    {
        var d = new OpenFileDialog { Filter = "Excel (*.xlsx)|*.xlsx" };
        return d.ShowDialog(owner) == true ? d.FileName : null;
    }
}
