using LifeVerse.Shared.Gameplay;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The menu of the right button for a friend: going to them, the favourite mark and their settings.</summary>
public sealed class PersonMenuFriendTests
{
    private static PersonChoice Of(PersonFacts facts, PersonAction action) => PersonContextActions.For(facts).FirstOrDefault(c => c.Action == action)!;

    [Fact]
    public void AFriendCanBeGoneToOnlyWhenTheyAllowIt()
    {
        var allowed = Of(new PersonFacts("friend", CanGoTo: true, SameIsland: false), PersonAction.GoToFriend); Assert.True(allowed.Enabled); Assert.Equal("Ir até o amigo", allowed.Label);
        var shut = Of(new PersonFacts("friend"), PersonAction.GoToFriend); Assert.False(shut.Enabled); Assert.Contains("não deixa", shut.Hint);
        Assert.Null(Of(new PersonFacts("none"), PersonAction.GoToFriend)); Assert.Null(Of(new PersonFacts("pending_out"), PersonAction.GoToFriend)); // only friends
        Assert.False(Of(new PersonFacts("friend", BlockedMe: true, CanGoTo: true), PersonAction.GoToFriend).Enabled);
    }

    [Fact]
    public void TheFavouriteMarkAndTheSettingsAreForFriends()
    {
        Assert.Equal(PersonAction.Favorite, PersonContextActions.For(new PersonFacts("friend")).Single(c => c.Label.Contains("favoritos")).Action);
        Assert.Equal(PersonAction.Unfavorite, PersonContextActions.For(new PersonFacts("friend", Favorite: true)).Single(c => c.Label.Contains("favoritos")).Action);
        Assert.NotNull(Of(new PersonFacts("friend"), PersonAction.FriendSettings));
        foreach (var other in new[] { "none", "pending_in", "pending_out" }) { Assert.Null(Of(new PersonFacts(other), PersonAction.FriendSettings)); Assert.Null(Of(new PersonFacts(other), PersonAction.Favorite)); }
        Assert.Null(Of(new PersonFacts("friend", BlockedByMe: true), PersonAction.FriendSettings)); // somebody blocked is offered nothing social
    }
}
