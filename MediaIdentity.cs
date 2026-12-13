// Identifies media independently of its path when Jellyfin has stable metadata.

using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Jellynew;

internal static class MediaIdentity
{
    private static readonly MetadataProvider[] ScreenProviders =
    [
        MetadataProvider.Tmdb,
        MetadataProvider.Tvdb,
        MetadataProvider.Imdb,
        MetadataProvider.TvMaze
    ];

    private static readonly MetadataProvider[] AlbumProviders = [MetadataProvider.MusicBrainzAlbum, MetadataProvider.AudioDbAlbum];

    public static string GetKey(Guid libraryId, BaseItem item)
    {
        var identity = item switch
        {
            Episode episode => FindProviderKey(episode, ScreenProviders) ?? GetEpisodeKey(episode),
            Season season => GetSeasonKey(season) ?? FindProviderKey(season, ScreenProviders),
            MusicAlbum album => FindProviderKey(album, AlbumProviders),
            MusicArtist artist => FindProviderKey(artist, [MetadataProvider.MusicBrainzArtist, MetadataProvider.AudioDbArtist]),
            Audio track when track is not AudioBook => FindProviderKey(track, [MetadataProvider.MusicBrainzTrack]) ?? GetTrackKey(track),
            _ => FindProviderKey(item, ScreenProviders) ?? FindOtherProviderKey(item)
        };

        return $"{libraryId:N}/{item.GetBaseItemKind()}/{identity ?? $"path/{item.Path}"}";
    }

    private static string? GetEpisodeKey(Episode episode)
    {
        if (episode.ParentIndexNumber is not (>= 0 and var seasonNumber)
            || episode.IndexNumber is not (>= 0 and var episodeNumber)
            || episode.Series is not { } series)
        {
            return null;
        }

        var endNumber = episode.IndexNumberEnd ?? episodeNumber;
        return FormattableString.Invariant($"episode/{seasonNumber}/{episodeNumber}/{endNumber}/{GetSeriesKey(series)}");
    }

    private static string? GetSeasonKey(Season season)
    {
        return season.IndexNumber is >= 0 and var number && season.Series is { } series
            ? FormattableString.Invariant($"season/{number}/{GetSeriesKey(series)}")
            : null;
    }

    private static string GetSeriesKey(Series series)
        => FindProviderKey(series, ScreenProviders) ?? $"item/{series.Id:N}";

    private static string? GetTrackKey(Audio track)
    {
        if (track.IndexNumber is not (> 0 and var trackNumber) || track.AlbumEntity is not { } album)
        {
            return null;
        }

        var discNumber = track.ParentIndexNumber is > 0 ? track.ParentIndexNumber.Value : 1;
        var albumKey = FindProviderKey(album, AlbumProviders) ?? $"item/{album.Id:N}";
        return FormattableString.Invariant($"track/{discNumber}/{trackNumber}/{albumKey}");
    }

    private static string? FindProviderKey(BaseItem item, ReadOnlySpan<MetadataProvider> providers)
    {
        foreach (var provider in providers)
        {
            if (item.GetProviderId(provider)?.Trim() is { Length: > 0 } id)
            {
                return FormatProviderKey(provider.ToString(), id);
            }
        }

        return null;
    }

    private static string? FindOtherProviderKey(BaseItem item)
    {
        foreach (var (provider, id) in item.ProviderIds.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(provider) && !string.IsNullOrWhiteSpace(id))
            {
                return FormatProviderKey(provider, id.Trim());
            }
        }

        return null;
    }

    private static string FormatProviderKey(string provider, string id)
        => $"provider/{Uri.EscapeDataString(provider.Trim().ToUpperInvariant())}/{id}";
}
