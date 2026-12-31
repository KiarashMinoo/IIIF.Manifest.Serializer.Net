using System;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class PanZoomControllerTests
{
    private const double Precision = 1e-6;

    // 4000x2000 content in a 1000x800 view: fits at 0.25, leaving 150 px above and below.
    private static PanZoomController Create(PanZoomOptions? options = null)
    {
        var controller = new PanZoomController(options);
        controller.SetContentSize(4000, 2000);
        controller.SetViewSize(1000, 800);
        return controller;
    }

    private static TimeSpan Ms(double milliseconds)
    {
        return TimeSpan.FromMilliseconds(milliseconds);
    }

    [Fact]
    public void Viewport_Should_BeEmpty_UntilBothSizesAreSet()
    {
        var controller = new PanZoomController();
        controller.Viewport.IsEmpty.Should().BeTrue();

        controller.SetViewSize(1000, 800);
        controller.ZoomAt(2, 0, 0);
        controller.Pan(10, 10);
        controller.FitToView();
        controller.Viewport.IsEmpty.Should().BeTrue();

        controller.SetContentSize(4000, 2000);
        controller.Viewport.Should().Be(new Viewport(0, -600, 0.25, 1000, 800));
    }

    [Fact]
    public void SetViewSize_Should_FitTheContent_WhenTheContentSizeIsAlreadyKnown()
    {
        Create().Viewport.Should().Be(new Viewport(0, -600, 0.25, 1000, 800));
    }

    [Fact]
    public void SetViewSize_Should_FitAgain_WhenTheContentWasFitted()
    {
        var controller = Create();

        controller.SetViewSize(2000, 800);

        controller.Viewport.Should().Be(new Viewport(-500, 0, 0.4, 2000, 800));
    }

    [Fact]
    public void SetViewSize_Should_KeepCenterAndScale_WhenZoomedIn()
    {
        var controller = Create();
        controller.ZoomTo(1);
        var center = controller.Viewport.ToContent(500, 400);

        controller.SetViewSize(600, 400);

        controller.Viewport.Scale.Should().Be(1);
        controller.Viewport.ToContent(300, 200).Should().Be(center);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1)]
    public void Sizes_Should_BeRejected_WhenTheyAreNotUsable(double size)
    {
        var controller = Create();

        controller.Invoking(x => x.SetViewSize(size, 100)).Should().Throw<ArgumentOutOfRangeException>();
        controller.Invoking(x => x.SetViewSize(100, size)).Should().Throw<ArgumentOutOfRangeException>();
        controller.Invoking(x => x.SetContentSize(size, 100)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Constructor_Should_RejectANaNCoastingSpeed()
    {
        var create = () => new PanZoomController(new PanZoomOptions { MinCoastingSpeed = double.NaN });

        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SetViewSize_Should_RaiseViewportChangedOnce()
    {
        var controller = Create();
        var count = 0;
        controller.ViewportChanged += (_, _) => count++;

        controller.SetViewSize(500, 400);
        controller.SetViewSize(500, 400);

        count.Should().Be(1);
    }

    [Fact]
    public void ZoomAt_Should_KeepTheContentUnderThePointerInPlace()
    {
        var controller = Create();
        var before = controller.Viewport.ToContent(300, 350);

        controller.ZoomAt(4, 300, 350);

        controller.Viewport.Scale.Should().Be(1);
        var after = controller.Viewport.ToContent(300, 350);
        after.X.Should().BeApproximately(before.X, Precision);
        after.Y.Should().BeApproximately(before.Y, Precision);
    }

    [Fact]
    public void ZoomAt_Should_StayWithinTheScaleLimits()
    {
        var controller = Create(new PanZoomOptions { MaxScale = 2, MinScaleRelativeToFit = 0.5 });

        controller.ZoomAt(1000, 500, 400);
        controller.Viewport.Scale.Should().Be(2);

        controller.ZoomAt(0.0001, 500, 400);
        controller.Viewport.Scale.Should().Be(0.125);
        controller.Viewport.VisibleRegion.Should().Be(new ContentRegion(-2000, -2200, 8000, 6400), "content smaller than the view is centered");
    }

    [Fact]
    public void MaxScale_Should_AllowFittingContentSmallerThanTheView()
    {
        var controller = new PanZoomController(new PanZoomOptions { MaxScale = 2 });
        controller.SetContentSize(100, 100);
        controller.SetViewSize(1000, 1000);

        controller.Viewport.Scale.Should().Be(10);
        controller.MaxScale.Should().Be(10);
    }

    [Fact]
    public void Pan_Should_StopAtTheEdges_AndKeepSmallerContentCentered()
    {
        var controller = Create();
        controller.Pan(50, 50);
        controller.Viewport.Should().Be(new Viewport(0, -600, 0.25, 1000, 800));

        controller.ZoomTo(1);
        controller.Pan(-100, 50);
        controller.Viewport.Should().Be(new Viewport(1600, 550, 1, 1000, 800));

        controller.Pan(-100_000, 100_000);
        controller.Viewport.Should().Be(new Viewport(3000, 0, 1, 1000, 800));
    }

    [Fact]
    public void Drag_Should_MoveTheContentWithThePointer()
    {
        var controller = Create();
        controller.ZoomTo(1);

        controller.BeginInteraction(Ms(0));
        controller.Drag(30, -20, Ms(16));

        controller.Phase.Should().Be(PanZoomPhase.Interacting);
        controller.Viewport.Should().Be(new Viewport(1470, 620, 1, 1000, 800));
    }

    [Fact]
    public void Drag_Should_Throw_WithoutAGesture()
    {
        var controller = Create();

        controller.Invoking(x => x.Drag(1, 1, Ms(0))).Should().Throw<InvalidOperationException>();
        controller.Invoking(x => x.EndInteraction(Ms(0))).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void EndInteraction_Should_CoastAtTheReleaseSpeed()
    {
        var controller = Create();
        controller.ZoomTo(4);
        controller.BeginInteraction(Ms(0));
        // A slow start must not count: the speed is measured over the last 100 ms, at 1 px/ms.
        for (var time = 10; time <= 500; time += 10) controller.Drag(time <= 300 ? 0 : -10, 0, Ms(time));
        controller.EndInteraction(Ms(500));
        controller.Phase.Should().Be(PanZoomPhase.Coasting);
        var start = controller.Viewport.X;

        bool isMoving;
        do isMoving = controller.Advance(Ms(16));
        while (isMoving);

        controller.Phase.Should().Be(PanZoomPhase.Idle);
        // 1000 px/s decaying to the 20 px/s cutoff covers just under v/k = 250 px, or 62.5 content units.
        (controller.Viewport.X - start).Should().BeInRange(60, 62.5);
    }

    [Fact]
    public void EndInteraction_Should_NotCoast_WhenThePointerRestedBeforeTheRelease()
    {
        var controller = Create();
        controller.ZoomTo(1);
        controller.BeginInteraction(Ms(0));
        controller.Drag(-100, 0, Ms(50));

        controller.EndInteraction(Ms(400));

        controller.Phase.Should().Be(PanZoomPhase.Idle);
        controller.Advance(Ms(16)).Should().BeFalse();
    }

    [Fact]
    public void Advance_Should_NotDependOnTheFrameRate()
    {
        var smooth = CreateCoasting();
        var choppy = CreateCoasting();

        for (var i = 0; i < 20; i++) smooth.Advance(Ms(10));
        choppy.Advance(Ms(200));

        smooth.Viewport.X.Should().BeApproximately(choppy.Viewport.X, Precision);
        smooth.Viewport.Y.Should().BeApproximately(choppy.Viewport.Y, Precision);
    }

    [Fact]
    public void Advance_Should_Stop_WhenTheEdgeIsReached()
    {
        var controller = CreateCoasting();
        controller.Pan(100_000, 100_000);
        controller.BeginInteraction(Ms(0));
        controller.Drag(10, 10, Ms(10));
        controller.EndInteraction(Ms(10));

        controller.Advance(Ms(16)).Should().BeFalse();
        controller.Phase.Should().Be(PanZoomPhase.Idle);
    }

    [Fact]
    public void ZoomAt_Should_StopCoasting_ButNotAGesture()
    {
        var controller = CreateCoasting();
        controller.ZoomAt(1.1, 0, 0);
        controller.Phase.Should().Be(PanZoomPhase.Idle);

        controller.BeginInteraction(Ms(0));
        controller.ZoomAt(1.1, 0, 0);
        controller.Phase.Should().Be(PanZoomPhase.Interacting);
    }

    [Fact]
    public void SetContentSize_Should_ResetTheViewForANewPage()
    {
        var controller = CreateCoasting();

        controller.SetContentSize(1000, 1600);

        controller.Phase.Should().Be(PanZoomPhase.Idle);
        controller.Viewport.Should().Be(new Viewport(-500, 0, 0.5, 1000, 800));
    }

    [Fact]
    public void ShowRegion_Should_FitTheRegion_AsFarAsTheContentEdgesAllow()
    {
        var controller = new PanZoomController();
        controller.ShowRegion(new ContentRegion(0, 0, 10, 10)); // too early, ignored
        controller.SetContentSize(4000, 1000);
        controller.SetViewSize(1000, 1000);

        controller.ShowRegion(new ContentRegion(1000, 0, 1000, 1000));
        controller.Viewport.Should().Be(new Viewport(1000, 0, 1, 1000, 1000));

        controller.ShowRegion(new ContentRegion(0, 0, 500, 100));
        controller.Viewport.Should().Be(new Viewport(0, 0, 2, 1000, 1000));

        controller.ShowRegion(new ContentRegion(2000, 500, 10, 10));
        controller.Viewport.Scale.Should().Be(controller.MaxScale);
        controller.Invoking(x => x.ShowRegion(default)).Should().Throw<ArgumentOutOfRangeException>();
    }

    private static PanZoomController CreateCoasting()
    {
        var controller = Create();
        controller.ZoomTo(4);
        controller.BeginInteraction(Ms(0));
        controller.Drag(-50, -30, Ms(50));
        controller.EndInteraction(Ms(50));
        controller.Phase.Should().Be(PanZoomPhase.Coasting);
        return controller;
    }
}
