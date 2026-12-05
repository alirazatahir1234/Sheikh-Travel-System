namespace SheikhTravelSystem.Application.Common;

public static class CargoClearancePermissions
{
    public const string View = "Cargo.View";
    public const string Manage = "Cargo.Manage";
    public const string DocumentsManage = "Cargo.Documents.Manage";
    public const string CustomsManage = "Cargo.Customs.Manage";
    public const string FinanceView = "Cargo.Finance.View";
    public const string FinanceManage = "Cargo.Finance.Manage";
    public const string PiiView = "Cargo.Pii.View";

    public static readonly string[] All =
    [
        View,
        Manage,
        DocumentsManage,
        CustomsManage,
        FinanceView,
        FinanceManage,
        PiiView
    ];
}
