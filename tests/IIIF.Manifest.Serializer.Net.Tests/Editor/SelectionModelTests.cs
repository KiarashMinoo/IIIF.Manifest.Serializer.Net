using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Nodes;

namespace IIIF.Manifests.Serializer.Tests.Editor;

public class SelectionModelTests
{
    private readonly CanvasReference _a = new("same");
    private readonly CanvasReference _b = new("same");

    [Fact]
    public void Add_Should_ReplaceTheItem_UnlessSeveralAreAllowed()
    {
        var selection = new SelectionModel();

        selection.Add(_a);
        selection.Add(_b);
        selection.Items.Should().Equal(_b);

        selection.AllowsMultiple = true;
        selection.Add(_a);
        selection.Items.Should().Equal(_b, _a);
        selection.Current.Should().BeSameAs(_a);

        selection.AllowsMultiple = false;
        selection.Items.Should().Equal(_a);
    }

    [Fact]
    public void Toggle_Should_AddAndRemove()
    {
        var selection = new SelectionModel { AllowsMultiple = true };

        selection.Toggle(_a);
        selection.Toggle(_b);
        selection.Toggle(_a);

        selection.Items.Should().Equal(_b);
    }

    [Fact]
    public void Changed_Should_BeRaisedOnce_AndOnlyForRealChanges()
    {
        var selection = new SelectionModel { AllowsMultiple = true };
        var count = 0;
        selection.Changed += (_, _) => count++;

        selection.Select([_a, _b]);
        selection.Select([_a, _b]);
        selection.Add(_a);
        selection.Remove(new CanvasReference("same"));
        count.Should().Be(1);

        selection.Clear();
        selection.Clear();
        count.Should().Be(2);
        selection.Current.Should().BeNull();
    }
}
