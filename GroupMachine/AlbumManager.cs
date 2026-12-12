/*
 * GroupMachine - Groups photos and videos into albums (folders) based on time & location changes.
 * Copyright (c) 2025 Richard Lawrence
 * http://github.com/mrsilver76/groupmachine/
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 2 of the License, or
 * (at your option) any later version.
 *  
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

using System.Globalization;

namespace GroupMachine
{
    /// <summary>
    /// Groups media into albums using the time and distance thresholds.
    /// </summary>
    internal sealed class AlbumManager
    {
        /// <summary>
        /// Groups the media into albums, removes files that are duplicates within an album, names the albums, and numbers consecutive albums that share a name.
        /// </summary>
        public static void BuildAlbums()
        {
            // Assign album IDs based on the time and distance thresholds
            AssignAlbumIDs();
            // Remove files that duplicate another file in the same album, before the albums are named
            RemoveDuplicatesFromAlbums();
            // Now we can group the items by album ID and assign base album names
            AssignBaseAlbumNames();
            // Finally, if required, assign part numbers and apply them to the album names
            AssignAndApplyPartNumbers();
        }

        /// <summary>
        /// Assign a unique album ID to each media item. The album ID is incremented when the time or
        /// distance threshold is exceeded between consecutive items.
        /// </summary>
        private static void AssignAlbumIDs()
        {
            Logger.Write($"Allocating {Globals.MediaLabel} to albums...");

            int currentAlbumID = 1;
            Globals.ImageMetadataList[0].AlbumID = currentAlbumID;

            for (int i = 1; i < Globals.ImageMetadataList.Count; i++)
            {
                var prev = Globals.ImageMetadataList[i - 1];
                var curr = Globals.ImageMetadataList[i];

                bool thresholdExceeded = false;
                List<string> reasons = [];

                // Check the time difference between the two items
                if (Globals.TimeThreshold > 0)
                {
                    TimeSpan timeDiff = curr.DateCreated - prev.DateCreated;
                    if (timeDiff.TotalHours >= Globals.TimeThreshold)
                    {
                        thresholdExceeded = true;
                        reasons.Add($"time ({timeDiff.TotalHours:F2} hrs)");
                    }
                }

                // Check the distance between the two items (this will usually be photos)
                if (Globals.DistanceThreshold > 0 && curr.HasLocation && prev.HasLocation)
                {
                    double distance = GeoUtils.Haversine(curr.Latitude, curr.Longitude, prev.Latitude, prev.Longitude);
                    if (distance >= Globals.DistanceThreshold)
                    {
                        thresholdExceeded = true;
                        reasons.Add($"distance ({distance:F2} km)");
                    }
                }

                // If either threshold is exceeded, log the reason and increment the album ID
                if (thresholdExceeded)
                {
                    string prevName = Path.GetFileName(prev.FileName);
                    string currName = Path.GetFileName(curr.FileName);
                    Logger.Write($"Album break: {string.Join(" and ", reasons)} between {prevName} → {currName}", true);
                    currentAlbumID++;
                }
                curr.AlbumID = currentAlbumID;
            }
        }

        /// <summary>
        /// Groups the items by album ID and gives every item in a group the same base album name. The name comes from
        /// the date range of the group, or from its most common locations if the items have location names.
        /// </summary>
        private static void AssignBaseAlbumNames()
        {
            Logger.Write($"Grouping {Globals.MediaLabel} by album...");

            var groups = Globals.ImageMetadataList.GroupBy(img => img.AlbumID);

            Logger.Write("Determining album names...");

            // Names given out so far in this run, for -u (folders don't exist on disk yet)
            HashSet<string> assignedNames = new(StringComparer.OrdinalIgnoreCase);
            string? previousBaseName = null;
            string previousFinalName = string.Empty;

            foreach (var group in groups)
            {
                var items = group.ToList();

                DateTime firstDate = items.First().DateCreated.Date;
                DateTime lastDate = items.Last().DateCreated.Date;
                string albumName;

                // If there is no GeoNames database or no location names, name the album from its dates
                if (Globals.GeoNamesLookup == null || !items.Any(p => !string.IsNullOrEmpty(p.LocationName)))
                {
                    // Start with the first date as the album name
                    albumName = firstDate.ToString(Globals.DateFormat, CultureInfo.CurrentCulture);

                    // If the first and last dates are different, append the last date to the album name
                    // to make a range - but only do this if Globals.UseDateRange is true
                    if (firstDate != lastDate && Globals.UseDateRange)
                        albumName += $" - {lastDate.ToString(Globals.DateFormat, CultureInfo.CurrentCulture)}";
                }
                else
                {
                    // Location names present, generate name based on locations
                    albumName = MediaMetadataExtractor.GenerateAlbumNameFromLocations(items);
                }

                // Apply prefix template, if one has been specified
                if (!string.IsNullOrEmpty(Globals.AlbumPrefix))
                    albumName = DateHelper.ApplyTemplate(Globals.AlbumPrefix, firstDate, albumName);

                // With -u, make the name unique on disk and within this run.
                if (Globals.AvoidExistingFolders)
                {
                    string baseName = albumName;

                    // Consecutive albums with the same name are left to the part numbering,
                    // so reuse the previous album's final name
                    if (Globals.UsePartNumbers && baseName == previousBaseName)
                    {
                        albumName = previousFinalName;
                    }
                    else
                    {
                        string uniqueAlbumName = albumName;
                        int suffix = 1;

                        // Check if a folder with this name already exists on disk or has been given
                        // to an earlier album in this run, and if so, append a numeric suffix and
                        // try again until we find a unique name
                        while (assignedNames.Contains(uniqueAlbumName) ||
                               Directory.Exists(Path.Combine(Globals.DestinationFolder, uniqueAlbumName)))
                        {
                            uniqueAlbumName = $"{baseName} ({suffix})";
                            suffix++;
                        }

                        // If the album name needs adjusting, log this and then adjust it
                        if (uniqueAlbumName != albumName)
                        {
                            Logger.Write($"Adjusted '{albumName}' to '{uniqueAlbumName}' to avoid clash", true);
                            albumName = uniqueAlbumName;
                        }

                        assignedNames.Add(albumName);
                    }

                    previousBaseName = baseName;
                    previousFinalName = albumName;
                }

                // Now assign the album name to each item in the group
                foreach (var img in items)
                    img.AlbumName = albumName;
            }
        }

        /// <summary>
        /// Gives a sequential part number to consecutive albums that have the same name but different album IDs,
        /// for example photos taken on the same day where the distance threshold was exceeded. The album names
        /// of those albums are then updated to include the part number.
        /// </summary>
        private static void AssignAndApplyPartNumbers()
        {
            if (!Globals.UsePartNumbers)
                return;

            Logger.Write("Assigning part numbers and finalising album names...");

            if (Globals.ImageMetadataList.Count == 0)
                return;  // We shouldn't have got this far without metadata, but just in case

            Globals.ImageMetadataList[0].Part = 1;
            int part = 1;

            // Assign the part numbers based on AlbumID and AlbumName

            for (int i = 1; i < Globals.ImageMetadataList.Count; i++)
            {
                var prev = Globals.ImageMetadataList[i - 1];
                var curr = Globals.ImageMetadataList[i];

                if (curr.AlbumID != prev.AlbumID)
                {
                    // If the album IDs are different, but the album names are the same,
                    // then this is a different part of the same album
                    if (curr.AlbumName == prev.AlbumName)
                        part++;
                    else
                        part = 1;
                }

                curr.Part = part;
            }

            // Now append "(part n)" to the album names where applicable. We don't
            // want to append "(part 1)", as that is the default album name.

            foreach (var img in Globals.ImageMetadataList)
                if (img.Part >= 2)
                    img.AlbumName += $" (part {img.Part})";
        }

        /// <summary>
        /// Removes duplicate content from the same album. A duplicate is when two files have the same album ID,
        /// the same file size and the same SHA 256/512 hash. We don't delete any files from disk, we just
        /// remove them from the list of items to be processed.
        /// </summary>
        private static void RemoveDuplicatesFromAlbums()
        {
            // Don't do this if duplicate checking has been disabled
            if (Globals.NoDuplicateCheck)
                return;

            Logger.Write("Looking for potential duplicate content within albums...");

            // Group the files where they have the same album ID and file size. This gives us a list
            // of items that were taken around the same time and are coincidentally the same size,
            // which means they could be duplicates.

            var sizedFiles = Globals.ImageMetadataList.Where(item => item.FileSize != 0);
            var sizeGroups = sizedFiles.GroupBy(item => (item.AlbumID, item.FileSize));

            List<Globals.ImageMetadata> candidates = [];
            foreach (var sizeGroup in sizeGroups)
                if (sizeGroup.Count() > 1)
                    candidates.AddRange(sizeGroup);

            if (candidates.Count == 0)
                return;

            // Now hash all the candidates using SHA-256/512 because we want to be absolutely
            // sure that they really are duplicates. 

            Logger.Write($"Scanning {GrammarHelper.Pluralise(candidates.Count, "file", "files")} to identify duplicates...");

            ProgressBar.Total = candidates.Sum(file => file.FileSize);
            ProgressBar.Start();

            Parallel.ForEach(candidates, new ParallelOptions { MaxDegreeOfParallelism = Globals.MaxParallel }, candidate =>
            {
                try
                {
                    // Only hash if it hasn't already been hashed.
                    candidate.HashSHA ??= Hashing.ComputeSHA(candidate.FileName);
                }
                catch (Exception ex)
                {
                    // If we can't hash a file, log it and move on. It won't be checked for duplicates.
                    Logger.Write($"Could not hash {candidate.FileName}, so it was not checked for duplicates: {ex.Message}", true);
                }
                finally
                {
                    ProgressBar.Add(candidate.FileSize);
                }
            });

            ProgressBar.Stop();

            // Files with the same album ID and the same hash are definitely duplicates - so group them
            // together and mark all but the one with the shortest name as duplicates. This
            // is a very simple logic to ensure that "IMG_1234.jpg" is preferred over "IMG_1234 (1).jpg"
            // and "IMG_1234-copy.jpg".

            var hashedFiles = candidates.Where(file => file.HashSHA != null);
            var identicalSets = hashedFiles.GroupBy(file => (file.AlbumID, Convert.ToHexString(file.HashSHA!)));

            foreach (var identicalSet in identicalSets)
            {
                // Start by keeping the first one
                Globals.ImageMetadata keep = identicalSet.First();
                // Now find any that are shorter than the one we're keeping and keep that instead.
                foreach (var file in identicalSet)
                    if (Path.GetFileName(file.FileName).Length < Path.GetFileName(keep.FileName).Length)
                        keep = file;

                // Now look through the list again
                foreach (var file in identicalSet)
                {
                    // Don't touch! We're keeping that one
                    if (file == keep)
                        continue;

                    // Mark as a duplicate and log it.
                    file.IsDuplicate = true;
                    Logger.Write($"Duplicate {file.FileName} (album {file.AlbumID}) is identical to {keep.FileName}, which is kept", true);
                }
            }

            // Now walk through the entire list and remove the duplicate marked files from it.
            // We don't delete them from disk.

            int removed = Globals.ImageMetadataList.RemoveAll(file => file.IsDuplicate);
            if (removed == 0)
                return;

            Logger.Write($"Removed {GrammarHelper.Pluralise(removed, "duplicate", "duplicates")} from albums.");
        }
    }
}
