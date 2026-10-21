using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with #[test] fns in crates/base/src/index_path.rs.
public class IndexPathTests
{
    [Fact]
    public void TestIntoElementId()
    {
        var indexPath = IndexPath.New(2).WithSection(1).WithColumn(3);
        Assert.Equal("index-path(1,2,3)", indexPath.ToElementId());
    }

    [Fact]
    public void TestDisplay()
    {
        Assert.Equal(
            "IndexPath(section: 1, row: 2, column: 3)",
            IndexPath.New(2).WithSection(1).WithColumn(3).ToString());
    }

    [Fact]
    public void TestIndexPath()
    {
        var indexPath = default(IndexPath);
        Assert.Equal(0, indexPath.Section);
        Assert.Equal(0, indexPath.Row);
        Assert.Equal(0, indexPath.Column);

        indexPath = indexPath.WithSection(1).WithRow(2).WithColumn(3);
        Assert.Equal(1, indexPath.Section);
        Assert.Equal(2, indexPath.Row);
        Assert.Equal(3, indexPath.Column);
    }

    // Extra (no Rust test): eq_row semantics.
    [Fact]
    public void EqRowIgnoresColumn()
    {
        var a = IndexPath.New(2).WithSection(1).WithColumn(3);
        Assert.True(a.EqRow(a.WithColumn(9)));
        Assert.False(a.EqRow(a.WithRow(5)));
        Assert.False(a.EqRow(a.WithSection(0)));
    }
}
