namespace GpuiKit.Core;

/// <summary>
/// An index path in a list: section, row, column. Port of <c>index_path.rs</c>.
/// Immutable; the Rust builder methods <c>section()/row()/column()</c> become <c>With*</c>
/// (C# cannot have a method and property of the same name).
/// </summary>
public readonly record struct IndexPath(int Section, int Row, int Column)
{
    /// <summary>Creates a path with the given row; section and column are 0.</summary>
    public static IndexPath New(int row) => new(0, row, 0);

    public IndexPath WithSection(int section) => this with { Section = section };

    public IndexPath WithRow(int row) => this with { Row = row };

    public IndexPath WithColumn(int column) => this with { Column = column };

    /// <summary>Same section and row (column ignored).</summary>
    public bool EqRow(IndexPath other) => Section == other.Section && Row == other.Row;

    /// <summary>Equivalent of Rust's <c>From&lt;IndexPath&gt; for ElementId</c> (name form).</summary>
    public string ToElementId() => $"index-path({Section},{Row},{Column})";

    public override string ToString() => $"IndexPath(section: {Section}, row: {Row}, column: {Column})";
}
