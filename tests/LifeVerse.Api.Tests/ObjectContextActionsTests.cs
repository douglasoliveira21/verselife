using LifeVerse.Shared.Building;
using LifeVerse.Shared.Items;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The menu of the right button for objects: each situation shows only what fits it, and greys out (with the reason) what fits but cannot be done now.</summary>
public sealed class ObjectContextActionsTests
{
    private static readonly Guid Me = Guid.NewGuid(), Other = Guid.NewGuid();
    private static ObjectChoice? Find(IReadOnlyList<ObjectChoice> list, ObjectAction action) => list.FirstOrDefault(c => c.Action == action);
    private static IReadOnlyList<ObjectChoice> Menu(ObjectFacts f) => ObjectContextActions.For(f);

    [Fact]
    public void OnesOwnObjectOffersTakeTakeACopyDuplicateEditAndDelete()
    {
        var menu = Menu(new ObjectFacts(Me, Me, ItemRights.Standard));
        foreach (var a in new[] { ObjectAction.Take, ObjectAction.TakeCopy, ObjectAction.Duplicate, ObjectAction.Edit, ObjectAction.Delete, ObjectAction.Rename, ObjectAction.Properties, ObjectAction.Inspect, ObjectAction.Protect })
            Assert.True(Find(menu, a)?.Enabled == true, a.ToString());
        Assert.Null(Find(menu, ObjectAction.Buy)); Assert.Null(Find(menu, ObjectAction.ReturnToOwner));
        Assert.Equal(ObjectAction.Take, ObjectContextActions.Quick(menu)[0].Action); Assert.Equal(ObjectAction.TakeCopy, ObjectContextActions.Quick(menu)[1].Action);
    }

    [Fact]
    public void SomebodyElsesObjectShowsNoOwnersActions()
    {
        var menu = Menu(new ObjectFacts(Me, Other, ItemRights.Standard));
        foreach (var a in new[] { ObjectAction.Take, ObjectAction.TakeCopy, ObjectAction.Duplicate, ObjectAction.Edit, ObjectAction.Delete, ObjectAction.Rename, ObjectAction.Protect, ObjectAction.Scripts })
            Assert.Null(Find(menu, a));
        Assert.True(Find(menu, ObjectAction.Touch)!.Enabled); Assert.True(Find(menu, ObjectAction.Inspect)!.Enabled); Assert.True(Find(menu, ObjectAction.Properties)!.Enabled);
    }

    [Fact]
    public void AnObjectWithoutAnOwnerIsNobodysToTake()
    {
        var menu = Menu(new ObjectFacts(Me, Guid.Empty, ItemRights.Standard));
        Assert.Null(Find(menu, ObjectAction.Take)); Assert.Null(Find(menu, ObjectAction.Delete));
        Assert.NotNull(Find(menu, ObjectAction.Touch));
    }

    [Fact]
    public void APublicObjectOffersACopyOnlyWhenItCanBeCopiedAndPassedOn()
    {
        Assert.True(Find(Menu(new ObjectFacts(Me, Other, ItemRights.Standard, AnyoneCopy: true)), ObjectAction.TakeCopy)!.Enabled);
        var noTransfer = Find(Menu(new ObjectFacts(Me, Other, ItemRights.Copy | ItemRights.Modify, AnyoneCopy: true)), ObjectAction.TakeCopy)!;
        Assert.False(noTransfer.Enabled); Assert.Contains("adiante", noTransfer.Hint);
    }

    [Fact]
    public void ANoCopyObjectGreysOutTheCopiesButStillTakes()
    {
        var menu = Menu(new ObjectFacts(Me, Me, ItemRights.Modify | ItemRights.Transfer));
        Assert.False(Find(menu, ObjectAction.TakeCopy)!.Enabled); Assert.Contains("não pode ser copiado", Find(menu, ObjectAction.TakeCopy)!.Hint);
        Assert.False(Find(menu, ObjectAction.Duplicate)!.Enabled); Assert.True(Find(menu, ObjectAction.Take)!.Enabled);
        Assert.DoesNotContain(ObjectContextActions.Quick(menu), c => !c.Enabled);
    }

    [Fact]
    public void ANoModifyObjectCannotBeRenamed()
    {
        var menu = Menu(new ObjectFacts(Me, Me, ItemRights.Copy | ItemRights.Transfer));
        Assert.False(Find(menu, ObjectAction.Rename)!.Enabled); Assert.Contains("só mover", Find(menu, ObjectAction.Edit)!.Hint);
    }

    [Fact]
    public void AProtectedObjectOffersUnprotectAndGreysOutWhatChangesIt()
    {
        var menu = Menu(new ObjectFacts(Me, Me, ItemRights.Standard, EditLocked: true));
        Assert.True(Find(menu, ObjectAction.Unprotect)!.Enabled); Assert.Null(Find(menu, ObjectAction.Protect));
        foreach (var a in new[] { ObjectAction.Take, ObjectAction.Edit, ObjectAction.Delete }) { Assert.False(Find(menu, a)!.Enabled, a.ToString()); Assert.Contains("bloqueado", Find(menu, a)!.Hint); }
        Assert.True(Find(menu, ObjectAction.TakeCopy)!.Enabled); // copying does not change it
    }

    [Fact]
    public void AnObjectBeingEditedBySomebodyElseSaysWho()
    {
        var take = Find(Menu(new ObjectFacts(Me, Me, ItemRights.Standard, HeldBy: "Ana")), ObjectAction.Take)!;
        Assert.False(take.Enabled); Assert.StartsWith("Ana", take.Hint);
    }

    [Fact]
    public void ALinksetEditsThePartOrTheWholeAndTakesTheWhole()
    {
        var menu = Menu(new ObjectFacts(Me, Me, ItemRights.Standard, LinksetSize: 3));
        Assert.NotNull(Find(menu, ObjectAction.EditLinkset)); Assert.NotNull(Find(menu, ObjectAction.EditPart)); Assert.Null(Find(menu, ObjectAction.Edit));
        Assert.Contains("3 peças", Find(menu, ObjectAction.Take)!.Hint);
        Assert.Equal(ItemRights.Transfer, ObjectContextActions.LinksetRights([ItemRights.Standard, ItemRights.Transfer | ItemRights.Modify, ItemRights.Copy | ItemRights.Transfer]));
    }

    [Fact]
    public void WhoeverManagesTheLandMayReturnOrDeleteButNotTakeSomebodyElsesObject()
    {
        var menu = Menu(new ObjectFacts(Me, Other, ItemRights.Standard, ManagesLand: true));
        Assert.True(Find(menu, ObjectAction.ReturnToOwner)!.Enabled); Assert.True(Find(menu, ObjectAction.Delete)!.Enabled);
        Assert.Null(Find(menu, ObjectAction.Take)); Assert.Null(Find(menu, ObjectAction.Rename));
    }

    [Fact]
    public void AnObjectForSaleOffersToBuyAtItsPrice()
    {
        var menu = Menu(new ObjectFacts(Me, Other, ItemRights.Standard, SaleType: "copy", SalePrice: 1200, PayPrice: 5, Carried: 2));
        Assert.StartsWith("Comprar por VC$", Find(menu, ObjectAction.Buy)!.Label); Assert.NotNull(Find(menu, ObjectAction.Pay)); Assert.Equal("Abrir (2)", Find(menu, ObjectAction.Open)!.Label);
        Assert.StartsWith("Pegar grátis", Find(Menu(new ObjectFacts(Me, Other, ItemRights.Standard, SaleType: "original", SalePrice: 0)), ObjectAction.Buy)!.Label); // a free sale says so: it is still the owner's sale
        Assert.Null(Find(Menu(new ObjectFacts(Me, Me, ItemRights.Standard, SaleType: "copy", SalePrice: 1)), ObjectAction.Buy)); // one does not buy one's own
    }

    [Fact]
    public void TheQuickRingHoldsAtMostSevenActionsSoMoreFitsTheEighthSlice()
    {
        var menu = Menu(new ObjectFacts(Me, Me, ItemRights.Standard, LinksetSize: 2, Carried: 1));
        Assert.True(menu.Count > ObjectContextActions.QuickCount); Assert.Equal(ObjectContextActions.QuickCount, ObjectContextActions.Quick(menu).Count);
        Assert.All(ObjectContextActions.Labels.Keys, a => Assert.False(string.IsNullOrWhiteSpace(ObjectContextActions.Labels[a])));
    }

    [Fact]
    public void TheOwnerOfAnExactModelMayRebuildItsCollisionAndNobodyElse()
    {
        var mine = Find(Menu(new ObjectFacts(Me, Me, ItemRights.Standard, ExactModel: true)), ObjectAction.RebuildCollision)!; Assert.True(mine.Enabled); Assert.Equal("Refazer colisão", mine.Label);
        Assert.Null(Find(Menu(new ObjectFacts(Me, Me, ItemRights.Standard)), ObjectAction.RebuildCollision));   // a box or a model with a simple shape: nothing to rebuild
        Assert.Null(Find(Menu(new ObjectFacts(Me, Other, ItemRights.Standard, ManagesLand: true, ExactModel: true)), ObjectAction.RebuildCollision));   // the shape belongs to whoever sent the model
        Assert.False(Find(Menu(new ObjectFacts(Me, Me, ItemRights.Standard, EditLocked: true, ExactModel: true)), ObjectAction.RebuildCollision)!.Enabled);
        Assert.DoesNotContain(ObjectContextActions.Quick(Menu(new ObjectFacts(Me, Me, ItemRights.Standard, ExactModel: true))), c => c.Action == ObjectAction.RebuildCollision);   // a rare action: in "Mais…", not in the ring
    }
}
