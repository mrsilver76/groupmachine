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

using MetadataExtractor;
using System.Collections.Concurrent;

namespace GroupMachine
{
    /// <summary>
    /// Finds media files in the source folders and reads their metadata.
    /// </summary>
    internal sealed class MediaScanner
    {
        /// <summary>
        /// Reads each file's metadata and drops files outside the date range. Locations are not named here, because
        /// that needs the GeoNames database, which is loaded later.
        /// </summary>
        /// <returns>False if there is nothing to process (already reported), true otherwise.</returns>
        public static bool ScanFolders()
        {
            List<string> allFiles = [];

            foreach (var folder in Globals.SourceFolders)
            {
                Logger.Write($"Searching for {Globals.MediaLabel} in {folder}...");
                FindMediaFiles(folder, Globals.ScanRecursive, allFiles, folder);
            }

            int beforeCount = allFiles.Count;
            allFiles = new HashSet<string>(allFiles, StringComparer.Ordinal).ToList();
            int afterCount = allFiles.Count;

            if (beforeCount != afterCount)
                Logger.Write($"Removed {GrammarHelper.Pluralise(beforeCount - afterCount, "duplicate file", "duplicate files")} from the search results.", true);

            if (allFiles.Count == 0)
            {
                if (Globals.ScanRecursive)
                    Logger.Write($"No {Globals.MediaLabel} found in the source folders.");
                else
                    Logger.Write($"No {Globals.MediaLabel} found in the source folders. Did you forget -r (--recursive)?");
                return false;
            }

            // Now we have the list of files, we can work out the total size of the files to be processed,
            // which is used for progress reporting during the copy phase

            Logger.Write("Calculating total size of files to process...");
            long totalBytes = 0;

            Parallel.ForEach(allFiles, filePath =>
            {
                try
                {
                    var fileInfo = new FileInfo(filePath);
                    Interlocked.Add(ref totalBytes, fileInfo.Length);
                }
                catch (Exception ex)
                {
                    Logger.Write($"Error accessing {filePath} to calculate total size: {ex.Message}", true);
                    // We will continue without the size of the file, which may cause the progress bar to be inaccurate,
                    // but it's better than exiting
                }
            });

            Globals.TotalFileBytesToProcess = totalBytes;

            // Now we have the list of files, extract metadata from each one in parallel

            Logger.Write($"Extracting metadata from {GrammarHelper.Pluralise(allFiles.Count, "file", "files")}...");

            // Setup the progress bar

            ProgressBar.Total = Globals.TotalFileBytesToProcess;
            ProgressBar.Start();

            var concurrentList = new ConcurrentBag<Globals.ImageMetadata>();

            int unreadableCount = 0;

            Parallel.ForEach(allFiles, filePath =>
            {
                // If the file has vanished, count it as 0 bytes.
                long fileSize = 0;
                try
                {
                    fileSize = new FileInfo(filePath).Length;
                }
                catch (Exception)
                {
                    // Size unknown, as in the total-size calculation above
                }

                // Now extract the metadata. If there is an error, log it and continue with the next file.

                try
                {
                    var directories = ImageMetadataReader.ReadMetadata(filePath);

                    var metadata = new Globals.ImageMetadata { FileName = filePath, FileSize = fileSize };

                    MediaMetadataExtractor.ExtractDate(directories, filePath, metadata);

                    // Don't add the file to the list if it is outside the date range.
                    //
                    // Note: The Date range includes the start date but excludes the end date, so a file taken on the
                    // end date will not be processed. This is because the end date may not have fully ended, so there
                    // may be further content in the future on the same date!
                    if (Globals.DateTakenFrom.HasValue && metadata.DateCreated < Globals.DateTakenFrom.Value)
                        return;
                    if (Globals.DateTakenTo.HasValue && metadata.DateCreated >= Globals.DateTakenTo.Value)
                        return;

                    MediaMetadataExtractor.ExtractLocation(directories, metadata);
                    concurrentList.Add(metadata);
                }
                catch (Exception ex)
                {
                    Logger.Write($"Error reading metadata from {Path.GetFileName(filePath)}: {ex.Message}", true);
                    Interlocked.Increment(ref unreadableCount);
                }
                finally
                {
                    // Add the file size to the progress bar, even if there was an error
                    ProgressBar.Add(fileSize);
                }
            });

            ProgressBar.Stop();

            // Report if any files were unreadable. It's not fatal, so we don't exit.
            if (unreadableCount > 0)
                Logger.Write($"{GrammarHelper.Pluralise(unreadableCount, "file", "files")} could not be read (see the log).");

            // Copy the concurrent list to a normal list for further processing
            Globals.ImageMetadataList = [.. concurrentList];

            // Sort the list by date taken. This can be done later on, but it's easier to
            // understand what is going on in the logs if done now. We also order by filename
            // as a fallback so that the order is the same on every run, even if the files have the same date/time.
            Globals.ImageMetadataList.Sort((x, y) =>
            {
                int byDate = x.DateCreated.CompareTo(y.DateCreated);
                if (byDate != 0)
                    return byDate;

                // Fall back to the path so the order is the same on every run.
                return string.CompareOrdinal(x.FileName, y.FileName);
            });

            // If the date filter (or metadata errors) left nothing to process, there is
            // nothing for us to do.

            if (Globals.ImageMetadataList.Count == 0)
            {
                Logger.Write($"No {Globals.MediaLabel} are left to process. They either did not match the date/time criteria or could not be read.");
                return false;
            }

            return true;
        }

        /// <summary>
        /// Adds the media files in a folder (and, if requested, its subfolders) to the list. A folder that
        /// cannot be read is skipped with a warning, so it does not stop the rest of the scan.
        /// </summary>
        /// <param name="folder">The folder to search.</param>
        /// <param name="recursive">True to search the subfolders as well.</param>
        /// <param name="found">The list that the media files are added to.</param>
        /// <param name="source">The source folder as typed, used in the message when the destination is skipped.</param>
        private static void FindMediaFiles(string folder, bool recursive, List<string> found, string source)
        {
            string[] subfolders = [];

            try
            {
                found.AddRange(System.IO.Directory.GetFiles(folder).Where(MediaMetadataExtractor.IsMediaFile));

                if (recursive)
                    subfolders = System.IO.Directory.GetDirectories(folder);
            }
            catch (Exception ex)
            {
                Logger.Write($"Warning: {folder} was not scanned ({ex.GetType().Name}): {ex.Message}");
            }

            foreach (var subfolder in subfolders)
            {
                // Never treat the output of a previous run as input. Skip the destination folder if it is
                // inside the source folder, as it would otherwise be scanned endlessly. Only recursed
                // subfolders are skipped; a folder given as a source is always scanned. Don't ask me how I know :)
                if (CommandLineParser.IsSamePath(subfolder, Globals.DestinationFolder))
                {
                    Logger.Write($"Skipping destination folder '{subfolder}' inside source '{source}'.");
                    continue;
                }

                FindMediaFiles(subfolder, recursive, found, source);
            }
        }

        /// <summary>
        /// Enriches the location data for each media file in the ImageMetadataList by looking up
        /// the location name based on the latitude and longitude.
        /// </summary>
        public static void EnrichLocations()
        {
            Logger.Write("Enriching locations...");

            Parallel.ForEach(Globals.ImageMetadataList, metadata =>
            {
                MediaMetadataExtractor.EnrichLocation(metadata);

                Logger.Write(
                    $"Metadata from {Path.GetFileName(metadata.FileName)}: " +
                    $"Date={metadata.DateCreated}, " +
                    $"Location=({metadata.Latitude}, {metadata.Longitude}), " +
                    $"Name={metadata.LocationName}",
                    true);
            });
        }
    }
}