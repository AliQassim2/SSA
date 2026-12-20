using SSA.Core;

namespace SSA.App.Services;

public sealed record AppServices(SsaStore Store, ExcelService Excel, DialogService Dialogs, ToastService Toasts, ClassContext Classes);
