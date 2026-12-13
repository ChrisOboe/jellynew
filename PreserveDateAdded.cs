// Records and restores Date Added after Jellyfin's full library scan.
// https://github.com/jellyfin/jellyfin/blob/v12.4/MediaBrowser.Controller/Library/ILibraryPostScanTask.cs

using System.Text.Json;
using Jellyfin.Data.Enums;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellynew;

public sealed class PreserveDateAdded(
    ILibraryManager libraryManager,
    IItemPersistenceService persistence,
    IApplicationPaths paths,
    ILogger<PreserveDateAdded> logger) : ILibraryPostScanTask
{
    private readonly SemaphoreSlim _scanLock = new(1, 1);
    private readonly string _historyPath = Path.Combine(paths.DataPath, "jellynew", "date-added-v1.json");

    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        await _scanLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await ReconcileAsync(progress, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private async Task ReconcileAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var history = await ReadHistoryAsync(cancellationToken).ConfigureAwait(false);
        var libraries = libraryManager.GetUserRootFolder().Children.OfType<CollectionFolder>().ToArray();
        var items = libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes =
            [
                BaseItemKind.Movie, BaseItemKind.Series, BaseItemKind.Season, BaseItemKind.Episode,
                BaseItemKind.MusicArtist, BaseItemKind.MusicAlbum, BaseItemKind.Audio, BaseItemKind.MusicVideo,
                BaseItemKind.AudioBook, BaseItemKind.Book, BaseItemKind.PhotoAlbum, BaseItemKind.Photo,
                BaseItemKind.Video, BaseItemKind.Recording
            ],
            SourceTypes = [SourceType.Library],
            IsVirtualItem = false,
            EnableTotalRecordCount = false
        });

        var identified = new List<(BaseItem Item, string Key)>();
        var firstSeen = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        for (var index = 0; index < items.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = items[index];
            if (item.DateCreated == default || string.IsNullOrWhiteSpace(item.Path) || item.ExtraType is not null)
            {
                continue;
            }

            var membership = libraryManager.GetCollectionFolders(item, libraries);
            if (membership.Count != 1)
            {
                // One DateCreated cannot represent separate histories for overlapping libraries.
                continue;
            }

            var key = MediaIdentity.GetKey(membership[0].Id, item);
            identified.Add((item, key));
            if (!history.ContainsKey(key) && (!firstSeen.TryGetValue(key, out var firstDate) || item.DateCreated < firstDate))
            {
                firstSeen[key] = item.DateCreated;
            }

            if (index % 256 == 0)
            {
                progress.Report(50.0 * index / items.Count);
            }
        }

        // Save new dates before restoring anything, so an interrupted run can resume from the same history.
        if (firstSeen.Count > 0)
        {
            foreach (var (key, date) in firstSeen)
            {
                history.Add(key, date);
            }

            await WriteHistoryAsync(history, cancellationToken).ConfigureAwait(false);
        }

        var restored = 0;
        var updates = identified.Where(entry => entry.Item.DateCreated != history[entry.Key]);
        foreach (var batch in updates.Chunk(128))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var changed = new BaseItem[batch.Length];
            for (var index = 0; index < batch.Length; index++)
            {
                var (item, key) = batch[index];
                item.DateCreated = history[key];
                changed[index] = item;
            }

            // Write via Jellyfin's database service, without invoking NFO or other media-folder writers.
            persistence.SaveItems(changed, cancellationToken);
            foreach (var item in changed)
            {
                libraryManager.RegisterItem(item);
            }

            restored += changed.Length;
        }

        logger.LogInformation("Jellynew recorded {Recorded} new dates and restored {Restored} items", firstSeen.Count, restored);
        progress.Report(100);
    }

    private async Task<Dictionary<string, DateTime>> ReadHistoryAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(_historyPath);
            return await JsonSerializer.DeserializeAsync<Dictionary<string, DateTime>>(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false) ?? throw new InvalidDataException($"Jellynew history is empty: {_historyPath}");
        }
        catch (FileNotFoundException)
        {
            return new Dictionary<string, DateTime>(StringComparer.Ordinal);
        }
        catch (DirectoryNotFoundException)
        {
            return new Dictionary<string, DateTime>(StringComparer.Ordinal);
        }
    }

    private async Task WriteHistoryAsync(Dictionary<string, DateTime> history, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_historyPath)!);
        var temporaryPath = $"{_historyPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, history, cancellationToken: cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, _historyPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
