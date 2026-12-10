using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Data;
using LifeVerse.Shared.Avatar;
using LifeVerse.Api.Modules.Identity;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Users;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/users/me").RequireAuthorization().WithTags("Users");
        group.MapGet("", GetMeAsync)
            .Produces<UserSummary>().ProducesProblem(401).ProducesProblem(404);
        group.MapGet("/avatar", GetAvatarAsync).Produces<AvatarResponse>().ProducesProblem(404);
        group.MapPut("/avatar", SaveAvatarAsync).Produces<AvatarResponse>().ProducesValidationProblem().ProducesProblem(404);
        group.MapPut("/profile", UpdateProfileAsync);
        group.MapAvatarLookEndpoints();
        group.MapAccountPreferenceEndpoints();
        group.MapPrivacyChoiceEndpoints();
        group.MapAvatarModelEndpoints();
        group.MapAvatarWearableEndpoints();
        group.MapAvatarAttachmentEndpoints();
        group.MapAvatarAnimationEndpoints();
        endpoints.MapAnimationDownload();
        endpoints.MapWearableDownload();
        endpoints.MapSkinPictureDownload();
        endpoints.MapPublic();
        endpoints.MapGet("/api/v1/users/{userId:guid}/profile", PublicProfileAsync).RequireAuthorization().WithTags("Users");
        return endpoints;
    }

    private static async Task<IResult> UpdateProfileAsync(ProfileRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) { if (!TryGetUserId(context, out var userId)) return Results.Unauthorized(); if (request.Bio?.Length > 2000 || request.ProfilePhotoUrl?.Length > 1024 || request.PrivacyJson?.Length > 4096 || request.PrivacyJson is not null && !ProfileService.IsPrivacyDocument(request.PrivacyJson)) return Results.BadRequest(); var user = await db.Users.SingleOrDefaultAsync(x => x.Id == userId && x.DeletedAt == null, ct); if (user is null) return Results.NotFound(); user.Bio = request.Bio?.Trim() ?? user.Bio; user.ProfilePhotoUrl = request.ProfilePhotoUrl?.Trim(); if (request.PrivacyJson is not null) user.PrivacyJson = request.PrivacyJson; user.UpdatedAt = clock.GetUtcNow(); await db.SaveChangesAsync(ct); return Results.Ok(new { user.Id, user.Username, user.Bio, user.ProfilePhotoUrl, user.PrivacyJson }); }
    internal static async Task<IResult> PublicProfileAsync(Guid userId, HttpContext context, LifeVerseDbContext db, CancellationToken ct) { if (!TryGetUserId(context, out var viewer)) return Results.Unauthorized(); var user = await db.Users.AsNoTracking().Include(x => x.Avatar).SingleOrDefaultAsync(x => x.Id == userId && x.DeletedAt == null, ct); if (user is null) return Results.NotFound(); var isSelf = viewer == userId; var privacy = ProfileService.PrivacyOf(user.PrivacyJson); var showProfile = isSelf || !privacy.ProfilePrivate; return Results.Ok(new { user.Id, user.Username, displayName = user.Avatar?.DisplayName ?? user.Username, bio = showProfile ? user.Bio : string.Empty, photoUrl = showProfile ? user.ProfilePhotoUrl : null, joinedAt = user.CreatedAt, presence = await PrivacyChoices.SeesPresenceAsync(db, user, viewer, ct) ? user.PresenceStatus : "offline" }); }

    private static async Task<IResult> GetMeAsync(HttpContext context, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId)) return Results.Unauthorized();
        var user = await db.Users.AsNoTracking().Include(x => x.Avatar)
            .SingleOrDefaultAsync(x => x.Id == userId && x.DeletedAt == null, ct);
        return user is null ? Results.NotFound() : Results.Ok(new UserSummary(user.Id, user.Username, user.Email, user.Avatar?.DisplayName ?? user.Username));
    }

    private static async Task<IResult> GetAvatarAsync(HttpContext context, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!TryGetUserId(context, out var userId)) return Results.Unauthorized();
        await AvatarWearables.ReconcileForUserAsync(db, userId, ct);
        var avatar = await db.Avatars.AsNoTracking().Include(x => x.Appearance).Include(x => x.EquippedItems)
            .SingleOrDefaultAsync(x => x.UserId == userId, ct);
        return avatar is null ? Results.NotFound() : Results.Ok(ToResponse(avatar, await AvatarModels.ActiveAsync(db, avatar, ct), await AvatarWearables.WornInfoAsync(db, avatar, ct), await AvatarAnimations.FilesInfoAsync(db, avatar, ct), LifeVerse.Api.Modules.Groups.GroupService.LabelOf(await LifeVerse.Api.Modules.Groups.GroupService.ActiveOfAsync(db, avatar.UserId, ct))));
    }

    private static async Task<IResult> SaveAvatarAsync(SaveAvatarRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider timeProvider, CancellationToken ct)
    {
        if (!TryGetUserId(context, out var userId)) return Results.Unauthorized();
        await AvatarWearables.ReconcileForUserAsync(db, userId, ct);
        var avatar = await db.Avatars.Include(x => x.Appearance).Include(x => x.EquippedItems)
            .SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (avatar is null) return Results.NotFound();
        var errors = AvatarCatalog.Validate(request, await AvatarWearables.ResolverAsync(db, avatar.Id, ct));
        if (errors.Count == 0 && request.EquippedItems.Any(i => AvatarRules.IsCustom(i.ItemKey)) && await AvatarWearables.CheckOutfitAsync(db, avatar, request.EquippedItems, ct) is { Count: > 0 } outfit) errors["equippedItems"] = [.. outfit];
        if (errors.Count == 0 && await AvatarSkin.CheckPicturesAsync(db, userId, request.SkinSettingsJson, ct) is { } skin) errors["skinSettingsJson"] = [skin];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        ApplyAvatar(db, avatar, request, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(avatar, await AvatarModels.ActiveAsync(db, avatar, ct), await AvatarWearables.WornInfoAsync(db, avatar, ct), await AvatarAnimations.FilesInfoAsync(db, avatar, ct), LifeVerse.Api.Modules.Groups.GroupService.LabelOf(await LifeVerse.Api.Modules.Groups.GroupService.ActiveOfAsync(db, avatar.UserId, ct))));
    }

    /// <summary>Writes an already validated appearance into the avatar (the caller saves). Used by saving and by applying a saved look.</summary>
    public static void ApplyAvatar(LifeVerseDbContext db, Avatar avatar, SaveAvatarRequest request, DateTimeOffset now)
    {
        avatar.DisplayName = request.DisplayName.Trim();
        avatar.BaseModel = request.BaseModel;
        avatar.UpdatedAt = now;
        avatar.Appearance ??= new AvatarAppearance { Id = Guid.NewGuid(), AvatarId = avatar.Id, SkinColor = request.SkinColor, HairColor = request.HairColor, HairStyle = request.HairStyle, CreatedAt = now, UpdatedAt = now };
        avatar.Appearance.SkinColor = request.SkinColor.ToUpperInvariant();
        avatar.Appearance.HairColor = request.HairColor.ToUpperInvariant();
        avatar.Appearance.HairStyle = request.HairStyle;
        avatar.Appearance.EyeColor = string.IsNullOrWhiteSpace(request.EyeColor) ? avatar.Appearance.EyeColor : request.EyeColor.ToUpperInvariant();
        avatar.Appearance.BeardStyle = string.IsNullOrWhiteSpace(request.BeardStyle) ? avatar.Appearance.BeardStyle : request.BeardStyle;
        avatar.Appearance.BodySettingsJson = ValidJsonOrDefault(request.BodySettingsJson, avatar.Appearance.BodySettingsJson);
        avatar.Appearance.FaceSettingsJson = ValidJsonOrDefault(request.FaceSettingsJson, avatar.Appearance.FaceSettingsJson);
        avatar.Appearance.OutfitsJson = ValidJsonOrDefault(request.OutfitsJson, avatar.Appearance.OutfitsJson);
        avatar.Appearance.AttachmentsJson = ValidJsonOrDefault(request.AttachmentsJson, avatar.Appearance.AttachmentsJson);
        if (request.SkinSettingsJson is not null) avatar.Appearance.SkinSettingsJson = SkinRules.Write(SkinRules.Read(request.SkinSettingsJson));
        avatar.Appearance.CameraSensitivity = request.CameraSensitivity;
        avatar.Appearance.InvertCameraY = request.InvertCameraY;
        avatar.Appearance.UpdatedAt = now;

        var requestedSlots = request.EquippedItems.Select(x => x.Slot).ToHashSet(StringComparer.Ordinal);
        db.EquippedItems.RemoveRange(avatar.EquippedItems.Where(x => !requestedSlots.Contains(x.Slot)));
        foreach (var item in request.EquippedItems)
        {
            var equipped = avatar.EquippedItems.SingleOrDefault(x => x.Slot == item.Slot);
            if (equipped is null)
            {
                equipped = new EquippedItem { Id = Guid.NewGuid(), AvatarId = avatar.Id, Slot = item.Slot, ItemKey = item.ItemKey, TintColor = item.TintColor.ToUpperInvariant(), EquippedAt = now };
                avatar.EquippedItems.Add(equipped);
                db.EquippedItems.Add(equipped);
            }
            else
            {
                equipped.ItemKey = item.ItemKey;
                equipped.TintColor = item.TintColor.ToUpperInvariant();
                equipped.EquippedAt = now;
            }
        }
    }

    private static bool TryGetUserId(HttpContext context, out Guid userId) =>
        Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out userId);

    public static AvatarResponse ToResponse(Avatar avatar, AvatarModel? model = null, string wornJson = "[]", string animationFilesJson = "[]", string groupLabel = "")
    {
        var appearance = avatar.Appearance;
        return new AvatarResponse(avatar.Id, avatar.DisplayName, avatar.BaseModel,
            appearance?.SkinColor ?? "#C98F65", appearance?.HairColor ?? "#2B1B14", appearance?.HairStyle ?? "short",
            appearance?.EyeColor ?? "#4A3326", appearance?.BeardStyle ?? "none", appearance?.BodySettingsJson ?? "{}",
            appearance?.FaceSettingsJson ?? "{}", appearance?.OutfitsJson ?? "[]", appearance?.AttachmentsJson ?? "[]",
            appearance?.CameraSensitivity ?? 0.003f, appearance?.InvertCameraY ?? false,
            avatar.EquippedItems.OrderBy(x => x.Slot).Select(x => new EquippedItemRequest(x.Slot, x.ItemKey, x.TintColor)).ToList(),
            model?.Id, model?.ContentHash, model?.ScaleToStandard ?? 1f, model?.BoneMapJson ?? "{}", wornJson, appearance?.AnimationOverridesJson ?? "{}", animationFilesJson, null, groupLabel, appearance?.SkinSettingsJson ?? "{}", appearance?.BodyLayersJson ?? "[]");
    }
    private static string ValidJsonOrDefault(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
}

public sealed record ProfileRequest(string? Bio, string? ProfilePhotoUrl, string? PrivacyJson);
