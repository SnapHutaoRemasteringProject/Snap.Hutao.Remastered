// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model.Entity;
using Snap.Hutao.Remastered.Model.Intrinsic;
using Snap.Hutao.Remastered.Service.Metadata;
using Snap.Hutao.Remastered.Service.Metadata.ContextAbstraction;
using Snap.Hutao.Remastered.Web.Enka;
using Snap.Hutao.Remastered.Web.Enka.Model;
using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Binding;
using System.Collections.Immutable;
using ProfilePicture = Snap.Hutao.Remastered.Model.Metadata.Avatar.ProfilePicture;

namespace Snap.Hutao.Remastered.Service.User;

[Service(ServiceLifetime.Singleton, typeof(IProfilePictureService))]
public sealed partial class ProfilePictureService : IProfilePictureService
{
    private readonly IUidProfilePictureRepository uidProfilePictureRepository;
    private readonly IMetadataService metadataService;
    private readonly IServiceProvider serviceProvider;
    private readonly ITaskContext taskContext;

    private readonly Lock syncRoot = new();

    [GeneratedConstructor]
    public partial ProfilePictureService(IServiceProvider serviceProvider);

    public async ValueTask TryInitializeAsync(ViewModel.User.User user, CancellationToken token = default)
    {
        await taskContext.SwitchToMainThreadAsync();
        token.ThrowIfCancellationRequested();
        UserGameRole[] gameRoles = [.. user.UserGameRoles];
        await taskContext.SwitchToBackgroundAsync();
        foreach (UserGameRole userGameRole in gameRoles)
        {
            UidProfilePicture? profilePicture;
            lock (syncRoot)
            {
                profilePicture = uidProfilePictureRepository.SingleUidProfilePictureOrDefaultByUid(userGameRole.GameUid);
            }

            if (profilePicture is not null)
            {
                if (await TryAttachProfilePictureToUserGameRoleAsync(userGameRole, profilePicture, token).ConfigureAwait(false))
                {
                    continue;
                }
            }

            // Force update
            await RefreshUserGameRoleAsync(userGameRole, token).ConfigureAwait(false);
        }
    }

    public async ValueTask RefreshUserGameRoleAsync(UserGameRole userGameRole, CancellationToken token = default)
    {
        EnkaResponse? enkaResponse;
        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            EnkaClient enkaClient = scope.ServiceProvider.GetRequiredService<EnkaClient>();

            enkaResponse =
                await enkaClient.GetForwardPlayerInfoAsync(userGameRole, token).ConfigureAwait(false) ??
                await enkaClient.GetPlayerInfoAsync(userGameRole, token).ConfigureAwait(false);
        }

        if (enkaResponse is { PlayerInfo.ProfilePicture: { } innerProfilePicture })
        {
            UidProfilePicture profilePicture = UidProfilePicture.From(userGameRole, innerProfilePicture);

            // We don't use DbTransaction here because it's rather complicated
            // to handle transaction over multiple DbContext
            lock (syncRoot)
            {
                uidProfilePictureRepository.DeleteUidProfilePictureByUid(userGameRole.GameUid);
                uidProfilePictureRepository.UpdateUidProfilePicture(profilePicture);
            }

            await TryAttachProfilePictureToUserGameRoleAsync(userGameRole, profilePicture, token).ConfigureAwait(false);
        }
    }

    private async ValueTask<bool> TryAttachProfilePictureToUserGameRoleAsync(UserGameRole userGameRole, UidProfilePicture cache, CancellationToken token = default)
    {
        if (cache.RefreshTime.AddDays(15) < DateTimeOffset.Now)
        {
            return false;
        }

        if (!await metadataService.InitializeAsync().ConfigureAwait(false))
        {
            return false;
        }

        UserMetadataContext context = await metadataService.GetContextAsync<UserMetadataContext>(token).ConfigureAwait(false);

        await taskContext.SwitchToMainThreadAsync();

        // Game data can reference a picture before it appears in local metadata.
        ImmutableArray<ProfilePicture> pictures = context.ProfilePictures;
        ProfilePicture? picture = cache.ProfilePictureId is not 0U
            ? pictures.FirstOrDefault(p => p.Id == cache.ProfilePictureId)
            : null;

        if (picture is null && cache.AvatarId is not 0U)
        {
            picture = pictures.FirstOrDefault(p => p.UnlockType is ProfilePictureUnlockBy.Avatar && p.UnlockParameter == cache.AvatarId);
        }

        if (picture is null && cache.CostumeId is not 0U)
        {
            picture = pictures.FirstOrDefault(p => p.UnlockType is ProfilePictureUnlockBy.Costume && p.UnlockParameter == cache.CostumeId);
        }

        if (picture is null)
        {
            return false;
        }

        userGameRole.ProfilePictureIcon = picture.Icon;
        return true;
    }
}
