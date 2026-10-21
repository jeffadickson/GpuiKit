using Avalonia.Controls;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Themed, virtualized table. A thin subclass of <see cref="DataGrid"/> (which virtualizes rows) that applies the
/// <c>table.*</c> theme tokens through the <c>gk-table</c> style class. Columns, sorting, selection and
/// virtualization are DataGrid's.
/// </summary>
public class GkTable : DataGrid
{
    public GkTable()
    {
        Classes.Add("gk-table");
        AutoGenerateColumns = false;
        HeadersVisibility = DataGridHeadersVisibility.Column;
        GridLinesVisibility = DataGridGridLinesVisibility.Horizontal;
        IsReadOnly = true;
        CanUserSortColumns = true;
    }

    protected override Type StyleKeyOverride => typeof(DataGrid);
}
