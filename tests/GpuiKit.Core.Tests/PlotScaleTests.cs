using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// One-to-one with the #[test] fns in plot/scale/{linear,ordinal,band,point}.rs (4 + 3 + 7 + 11 = 25), then extras. Rust `Some(x)` is a nullable float.
public class PlotScaleTests
{
    private static float? Some(float v) => v;

    // ---- linear.rs ----

    [Fact]
    public void TestScaleLinear()
    {
        var scale = new ScaleLinear<double>(new[] { 1.0, 2.0, 3.0 }, (0f, 100f));
        Assert.Equal(Some(0f), scale.Tick(1.0));
        Assert.Equal(Some(50f), scale.Tick(2.0));
        Assert.Equal(Some(100f), scale.Tick(3.0));

        scale = new ScaleLinear<double>(new[] { 1.0, 2.0, 3.0 }, (100f, 0f));
        Assert.Equal(Some(100f), scale.Tick(1.0));
        Assert.Equal(Some(50f), scale.Tick(2.0));
        Assert.Equal(Some(0f), scale.Tick(3.0));
    }

    [Fact]
    public void TestScaleLinearUnorderedDomain()
    {
        var scale = new ScaleLinear<double>(new[] { 3.0, 1.0, 2.0 }, (0f, 100f));
        Assert.Equal(Some(0f), scale.Tick(1.0));
        Assert.Equal(Some(100f), scale.Tick(3.0));
    }

    [Fact]
    public void TestScaleLinearF32()
    {
        var scale = new ScaleLinear<float>(new[] { 0f, 4f }, (0f, 100f));
        Assert.Equal(Some(25f), scale.Tick(1f));
        Assert.Equal(Some(100f), scale.Tick(4f));
    }

    [Fact]
    public void TestScaleLinearEmpty()
    {
        var scale = new ScaleLinear<double>(Array.Empty<double>(), (0f, 100f));
        Assert.Null(scale.Tick(1.0));
        Assert.Null(scale.Tick(2.0));
        Assert.Null(scale.Tick(3.0));

        scale = new ScaleLinear<double>(new[] { 1.0, 2.0, 3.0 }, (0f, 0f));
        Assert.Equal(Some(0f), scale.Tick(1.0));
        Assert.Equal(Some(0f), scale.Tick(2.0));
        Assert.Equal(Some(0f), scale.Tick(3.0));
    }

    // ---- ordinal.rs ----

    [Fact]
    public void TestScaleOrdinal()
    {
        var scale = new ScaleOrdinal<string, int>(new[] { "a", "b", "c", "d", "e" }, new[] { 10, 20, 30 });

        Assert.Equal(Option<int>.Some(10), scale.Map("a"));
        Assert.Equal(Option<int>.Some(20), scale.Map("b"));
        Assert.Equal(Option<int>.Some(30), scale.Map("c"));
        Assert.Equal(Option<int>.Some(10), scale.Map("d"));
        Assert.Equal(Option<int>.Some(20), scale.Map("e"));
        Assert.Equal(Option<int>.None, scale.Map("f"));
    }

    [Fact]
    public void TestScaleOrdinalUnknown()
    {
        var scale = new ScaleOrdinal<string, int>(new[] { "a", "b", "c" }, new[] { 10, 20, 30 }).Unknown(0);

        Assert.Equal(Option<int>.Some(10), scale.Map("a"));
        Assert.Equal(Option<int>.Some(0), scale.Map("f"));
    }

    [Fact]
    public void TestScaleOrdinalColors()
    {
        var scale = new ScaleOrdinal<string, string>(new[] { "a", "b", "c", "d" }, new[] { "#1f77b4", "#ff7f0e", "#2ca02c" });

        Assert.Equal(Option<string>.Some("#1f77b4"), scale.Map("a"));
        Assert.Equal(Option<string>.Some("#ff7f0e"), scale.Map("b"));
        Assert.Equal(Option<string>.Some("#2ca02c"), scale.Map("c"));
        Assert.Equal(Option<string>.Some("#1f77b4"), scale.Map("d"));   // should cycle back to the first colour
    }

    // ---- band.rs ----

    [Fact]
    public void TestScaleBand()
    {
        var scale = new ScaleBand<int>(new[] { 1, 2, 3 }, (0f, 90f));
        Assert.Equal(Some(0f), scale.Tick(1));
        Assert.Equal(Some(30f), scale.Tick(2));
        Assert.Equal(Some(60f), scale.Tick(3));
        Assert.Equal(30f, scale.BandWidth());
    }

    [Fact]
    public void MaxBandWidthCapsTheWidthButNotTheTicks()
    {
        var wide = new ScaleBand<int>(new[] { 1, 2 }, (0f, 200f));
        var capped = new ScaleBand<int>(new[] { 1, 2 }, (0f, 200f)).MaxBandWidth(30f);
        Assert.Equal(100f, wide.BandWidth());
        Assert.Equal(30f, capped.BandWidth());
        Assert.Equal(wide.Tick(2), capped.Tick(2));
    }

    [Fact]
    public void TestScaleBandDedup()
    {
        // Simulates a grouped bar chart: 2 series x 3 categories = 6 entries, 3 unique.
        var scale = new ScaleBand<int>(new[] { 1, 2, 3, 1, 2, 3 }, (0f, 90f));
        Assert.Equal(3, scale.Len);
        Assert.Equal(Some(0f), scale.Tick(1));
        Assert.Equal(Some(30f), scale.Tick(2));
        Assert.Equal(Some(60f), scale.Tick(3));
        Assert.Equal(30f, scale.BandWidth());
    }

    [Fact]
    public void TestScaleBandStep()
    {
        // Adjacent bands start one step apart, whatever the padding.
        var scale = new ScaleBand<int>(new[] { 1, 2, 3 }, (0f, 90f));
        Assert.Equal(scale.Step(), scale.Tick(2)!.Value - scale.Tick(1)!.Value);

        var padded = new ScaleBand<int>(new[] { 1, 2, 3 }, (0f, 90f)).PaddingInner(0.4f).PaddingOuter(0.2f);
        Assert.True(MathF.Abs(padded.Step() - (padded.Tick(2)!.Value - padded.Tick(1)!.Value)) < 1e-4f);

        // A single band spans the range.
        Assert.Equal(90f, new ScaleBand<int>(new[] { 1 }, (0f, 90f)).Step());
    }

    [Fact]
    public void TestScaleBandCount()
    {
        ScaleBand<int> Scale(params int[] domain) =>
            new ScaleBand<int>(domain, (0f, 100f)).BandCount(4).PaddingInner(0.4f).PaddingOuter(0.2f);

        // The domain takes the leading bands, each placed as if all were full.
        var shortScale = Scale(1, 2);
        var full = Scale(1, 2, 3, 4);
        Assert.Equal(full.Tick(2), shortScale.Tick(2));
        Assert.Equal(full.BandWidth(), shortScale.BandWidth());
        Assert.Equal(full.Step(), shortScale.Step());

        // An empty band resolves past the domain rather than to its last value.
        Assert.Equal(3, shortScale.NearestIndex(full.Tick(4)!.Value));

        // A single value sits in the first band instead of the center.
        Assert.Equal(full.Tick(1), Scale(1).Tick(1));

        // A count below the domain's length has no effect.
        var domain = new ScaleBand<int>(new[] { 1, 2, 3 }, (0f, 90f));
        Assert.Equal(Some(60f), domain.BandCount(2).Tick(3));
    }

    [Fact]
    public void TestScaleBandZero()
    {
        var scale = new ScaleBand<int>(Array.Empty<int>(), (0f, 90f));
        Assert.Null(scale.Tick(1));
        Assert.Null(scale.Tick(2));
        Assert.Null(scale.Tick(3));
        Assert.Equal(0f, scale.BandWidth());

        var zeroRange = new ScaleBand<int>(new[] { 1, 2, 3 }, (0f, 0f));
        Assert.Equal(Some(0f), zeroRange.Tick(1));
        Assert.Equal(Some(0f), zeroRange.Tick(2));
        Assert.Equal(Some(0f), zeroRange.Tick(3));
        Assert.Equal(0f, zeroRange.BandWidth());
    }

    [Fact]
    public void TestScaleBandRangeStart()
    {
        var scale = new ScaleBand<int>(new[] { 1, 2, 3 }, (10f, 100f));
        Assert.Equal(Some(10f), scale.Tick(1));
        Assert.Equal(Some(40f), scale.Tick(2));
        Assert.Equal(1, scale.NearestIndex(41f));
        // The lower end leads whichever way the range is written.
        Assert.Equal(Some(10f), new ScaleBand<int>(new[] { 1, 2, 3 }, (100f, 10f)).Tick(1));
    }

    // ---- point.rs ----

    [Fact]
    public void TestScalePoint()
    {
        var scale = new ScalePoint<int>(new[] { 1, 2, 3 }, (0f, 100f));
        Assert.Equal(Some(0f), scale.Tick(1));
        Assert.Equal(Some(50f), scale.Tick(2));
        Assert.Equal(Some(100f), scale.Tick(3));
    }

    [Fact]
    public void TestScalePointRange()
    {
        var scale = new ScalePoint<int>(new[] { 1, 2, 3 }, (40f, 80f));
        Assert.Equal(Some(40f), scale.Tick(1));
        Assert.Equal(Some(60f), scale.Tick(2));
        Assert.Equal(Some(80f), scale.Tick(3));
    }

    [Fact]
    public void TestScalePointEmpty()
    {
        var scale = new ScalePoint<int>(Array.Empty<int>(), (0f, 100f));
        Assert.Null(scale.Tick(1));
        Assert.Null(scale.Tick(2));
        Assert.Null(scale.Tick(3));

        scale = new ScalePoint<int>(new[] { 1, 2, 3 }, (0f, 0f));
        Assert.Equal(Some(0f), scale.Tick(1));
        Assert.Equal(Some(0f), scale.Tick(2));
        Assert.Equal(Some(0f), scale.Tick(3));
    }

    [Fact]
    public void TestScalePointSingle()
    {
        var scale = new ScalePoint<int>(new[] { 1 }, (0f, 100f));
        Assert.Equal(Some(50f), scale.Tick(1));
    }

    [Fact]
    public void TestTickAtMatchesTick()
    {
        foreach (var domain in new[] { Array.Empty<int>(), new[] { 1 }, new[] { 1, 2, 3 }, new[] { 1, 2, 3, 4, 5 } })
        {
            var scale = new ScalePoint<int>(domain, (40f, 80f));
            for (var i = 0; i < domain.Length; i++)
            {
                Assert.Equal(scale.Tick(domain[i]), scale.TickAt(i));
            }
            Assert.Null(scale.TickAt(domain.Length));
        }
    }

    [Fact]
    public void TestNearestIndexBasic()
    {
        var scale = new ScalePoint<int>(new[] { 1, 2, 3 }, (0f, 100f));

        // Exact positions
        Assert.Equal(0, scale.NearestIndex(0f));
        Assert.Equal(1, scale.NearestIndex(50f));
        Assert.Equal(2, scale.NearestIndex(100f));

        // Between positions (should round to nearest)
        Assert.Equal(0, scale.NearestIndex(24f));   // closer to 0
        Assert.Equal(1, scale.NearestIndex(25f));   // equidistant, rounds to 1
        Assert.Equal(1, scale.NearestIndex(26f));   // closer to 50
        Assert.Equal(1, scale.NearestIndex(74f));   // closer to 50
        Assert.Equal(2, scale.NearestIndex(75f));   // equidistant, rounds to 2
        Assert.Equal(2, scale.NearestIndex(76f));   // closer to 100

        // Outside range
        Assert.Equal(0, scale.NearestIndex(-10f));  // below min
        Assert.Equal(2, scale.NearestIndex(150f));  // above max
    }

    [Fact]
    public void TestNearestIndexWithOffset()
    {
        var scale = new ScalePoint<int>(new[] { 1, 2, 3 }, (40f, 80f));

        // Exact positions: 40, 60, 80
        Assert.Equal(0, scale.NearestIndex(40f));
        Assert.Equal(1, scale.NearestIndex(60f));
        Assert.Equal(2, scale.NearestIndex(80f));

        // Between positions
        Assert.Equal(0, scale.NearestIndex(49f));   // closer to 40
        Assert.Equal(1, scale.NearestIndex(50f));   // equidistant, rounds to 1
        Assert.Equal(1, scale.NearestIndex(51f));   // closer to 60
        Assert.Equal(1, scale.NearestIndex(69f));   // closer to 60
        Assert.Equal(2, scale.NearestIndex(70f));   // equidistant, rounds to 2
        Assert.Equal(2, scale.NearestIndex(71f));   // closer to 80

        // Outside range
        Assert.Equal(0, scale.NearestIndex(30f));   // below min
        Assert.Equal(2, scale.NearestIndex(100f));  // above max
    }

    [Fact]
    public void TestNearestIndexEmpty()
    {
        var scale = new ScalePoint<int>(Array.Empty<int>(), (0f, 100f));
        Assert.Equal(0, scale.NearestIndex(0f));
        Assert.Equal(0, scale.NearestIndex(50f));
        Assert.Equal(0, scale.NearestIndex(100f));
    }

    [Fact]
    public void TestNearestIndexSingle()
    {
        var scale = new ScalePoint<int>(new[] { 1 }, (0f, 100f));
        Assert.Equal(0, scale.NearestIndex(0f));
        Assert.Equal(0, scale.NearestIndex(50f));
        Assert.Equal(0, scale.NearestIndex(100f));
    }

    [Fact]
    public void TestNearestIndexEmptyRange()
    {
        var scale = new ScalePoint<int>(new[] { 1, 2, 3 }, (0f, 0f));
        Assert.Equal(0, scale.NearestIndex(0f));
        Assert.Equal(0, scale.NearestIndex(50f));
        Assert.Equal(0, scale.NearestIndex(100f));
    }

    [Fact]
    public void TestReversedRange()
    {
        var scale = new ScalePoint<int>(new[] { 1, 2, 3 }, (100f, 0f));
        Assert.Equal(Some(100f), scale.Tick(1));
        Assert.Equal(Some(0f), scale.Tick(3));
        Assert.Equal(0, scale.NearestIndex(90f));
        Assert.Equal(2, scale.NearestIndex(10f));
    }

    // ---- Extra ----

    [Fact]
    public void ExtraLinearScaleWorksForDecimal()
    {
        var scale = new ScaleLinear<decimal>(new[] { 0m, 10m }, (0f, 200f));
        Assert.Equal(Some(50f), scale.Tick(2.5m));
    }

    [Fact]
    public void ExtraNearestIndexSaturatesLikeRustCastsInsteadOfOverflowing()
    {
        Assert.Equal(2, new ScalePoint<int>(new[] { 1, 2, 3 }, (0f, 100f)).NearestIndex(float.PositiveInfinity));
        Assert.Equal(0, new ScalePoint<int>(new[] { 1, 2, 3 }, (0f, 100f)).NearestIndex(float.NegativeInfinity));
        Assert.Equal(0, new ScalePoint<int>(new[] { 1, 2, 3 }, (0f, 100f)).NearestIndex(float.NaN));
        var band = new ScaleBand<int>(new[] { 1, 2, 3 }, (0f, 90f));
        Assert.Equal(2, band.NearestIndex(float.PositiveInfinity));
        Assert.Equal(0, band.NearestIndex(float.NegativeInfinity));
        Assert.Equal(0, band.NearestIndex(float.NaN));
        // A zero-width range divides by zero: NaN or infinity, never an exception.
        var flat = new ScaleBand<int>(new[] { 1, 2, 3 }, (0f, 0f));
        Assert.Equal(0, flat.NearestIndex(0f));
        Assert.InRange(flat.NearestIndex(50f), 0, 2);
    }

    [Fact]
    public void ExtraOrdinalWithAnEmptyRangeHasNoValueUnlessUnknownCoversOnlyMissingKeys()
    {
        var scale = new ScaleOrdinal<string, int>().Domain(new[] { "a" }).Unknown(-1);
        Assert.Equal(Option<int>.None, scale.Map("a"));     // known key, empty range
        Assert.Equal(Option<int>.Some(-1), scale.Map("z"));  // unknown key
        scale.Range(new[] { 7 });
        Assert.Equal(Option<int>.Some(7), scale.Map("a"));
    }

    [Fact]
    public void ExtraBandNearestIndexIsZeroForOneOrNoBands()
    {
        Assert.Equal(0, new ScaleBand<int>(Array.Empty<int>(), (0f, 90f)).NearestIndex(40f));
        Assert.Equal(0, new ScaleBand<int>(new[] { 1 }, (0f, 90f)).NearestIndex(80f));
    }
}
