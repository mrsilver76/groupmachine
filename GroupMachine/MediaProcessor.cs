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
using System.Runtime.InteropServices;
using System.Text;

namespace GroupMachine
{
    /// <summary>
    /// Copies, moves or links media into album folders, creates the folders and sets their dates.
    /// </summary>
    internal sealed class MediaProcessor
    {
        /// <summary>Number of soft links created because a hard link could not be made.</summary>
        private static int _softLinksCreated;

        /// <summary>How many times to retry a file that another process has locked.</summary>
        private const int LockRetries = 3;

        /// <summary>Pause in milliseconds between those retries.</summary>
        private const int LockRetryDelayMs = 2000;

        /// <summary>
        /// True if the error means the file is shared by another process (32, sharing violation) or locked by
        /// another process (33, lock violation). These are the only errors that are retried.
        /// </summary>
        /// <param name="ex">The error raised by the file operation.</param>
        /// <returns>True if the operation is worth retrying.</returns>
        private static bool IsLockViolation(IOException ex) => (ex.HResult & 0xFFFF) is 32 or 33;

        /// <summary>
        /// Processes media by moving or copying them to the destination folder and updates
        /// folder timestamps.
        /// </summary>
        /// <returns>The number of files that failed to process (0 if all succeeded).</returns>
        public static int ProcessMedia()
        {
            Logger.Write($"{Globals.CopyModeText} to new albums...");

            int success = 0, failure = 0;

            // Set up the progress bar. Only the files that passed the date filter are processed, so total those.
            ProgressBar.Total = Globals.ImageMetadataList.Sum(m => m.FileSize);
            ProgressBar.Start();

            // Use Parallel.ForEach to process images concurrently.
            Parallel.ForEach(Globals.ImageMetadataList, new ParallelOptions { MaxDegreeOfParallelism = Globals.MaxParallel }, imageMetadata =>
            {
                string albumPath = Path.Combine(Globals.DestinationFolder, imageMetadata.AlbumName);
                string destinationFilePath = Path.Combine(albumPath, Path.GetFileName(imageMetadata.FileName));

                // Copy or move the file to the destination folder with a unique name
                bool result = CopyOrMoveFileWithUniqueName(imageMetadata.FileName, destinationFilePath);

                if (result)
                    Interlocked.Increment(ref success);
                else
                    Interlocked.Increment(ref failure);

                // Update the progress bar with the size of the processed file
                ProgressBar.Add(imageMetadata.FileSize);

            });

            ProgressBar.Stop();

            if (_softLinksCreated > 0)
                Logger.Write($"Note: {GrammarHelper.Pluralise(_softLinksCreated, "hard link", "hard links")} could not be created, reverted to soft links instead.", true);

            Logger.Write($"Processed {GrammarHelper.Pluralise(success, "files", "files")} with {GrammarHelper.Pluralise(failure, "failure", "failures")}.");

            // Now we need to set the date of the folders to match that of the album.
            // It's not strictly necessary, but I hate seeing album folders over several years
            // all having exactly the same (recent) creation date.

            // Globals.ImageMetadataList is currently sorted by date, so the first file for each album path is the earliest. We can use 
            // a dictionary to store this earliest date.

            Dictionary<string, DateTime> albumDates = [];
            foreach (var item in Globals.ImageMetadataList)
            {
                string albumPath = Path.Combine(Globals.DestinationFolder, item.AlbumName);
                albumDates.TryAdd(albumPath, item.DateCreated);
            }

            // Now set the folder dates to match the earliest file in each album.

            Logger.Write($"Setting album folder dates to match {Globals.MediaLabel}...");
            foreach (var album in albumDates)
            {
                try
                {
                    Directory.SetCreationTime(album.Key, album.Value);
                    Directory.SetLastWriteTime(album.Key, album.Value);
                }
                catch (Exception ex)
                {
                    Logger.Write($"ERROR: Failed to set date for album folder '{album.Key}': {ex.Message}");
                }
            }

            // Save the last processed timestamp. However don't do this if there was a failure, otherwise
            // the next run (using -df last) will start beyond the error and you'll be left with a bunch
            // of content that wasn't processed.

            if (failure > 0)
                Logger.Write("Last processed timestamp has not been updated, as some files failed.");
            else if (Globals.ImageMetadataList.Count > 0)
            {
                var last = Globals.ImageMetadataList[^1];
                // Save if there is no existing timestamp, or if this one is newer
                if (Globals.LastProcessedTimestamp == null || Globals.LastProcessedTimestamp < last.DateCreated)
                    Globals.SaveLastProcessedTimestamp(last.DateCreated);
            }

            return failure;
        }

        /// <summary>
        /// Creates a folder for each album name.
        /// </summary>
        /// <returns>True if every folder exists afterwards (or this is a simulation); false if one could not be created.</returns>
        public static bool CreateAlbumFolders()
        {
            // Never allow this to happen if we are in test mode
            if (Globals.CurrentOperationMode == Globals.OperationMode.Simulation)
                return true;

            // Get unique album names so that folders can be created for them

            var albumPaths = Globals.ImageMetadataList
                .Select(meta => meta.AlbumName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct()
                .Select(name => Path.Combine(Globals.DestinationFolder, name))
                .ToList();

            // Create the album folders if they don't already exist

            foreach (var albumPath in albumPaths)
            {
                if (Directory.Exists(albumPath))
                    continue;

                try
                {
                    Directory.CreateDirectory(albumPath);
                }
                catch (Exception ex)
                {
                    Logger.Write($"ERROR: Failed to create album folder '{albumPath}': {ex.Message}");
                    return false;
                }

                Logger.Write($"Created album folder: {albumPath}", true);
            }

            return true;
        }

        /// <summary>
        /// Copies, moves or links a file to the destination. If a file with the same name already exists and is
        /// identical (compared by hash), nothing is transferred. A different file is given a numbered name, so
        /// existing files are never overwritten.
        /// </summary>
        /// <param name="sourceFilePath">The path to the source file.</param>
        /// <param name="destinationFilePath">The path to the destination file.</param>
        /// <returns>True if the file was processed or already exists at the destination;
        /// false if it failed (the reason is reported). A locked file is retried a few times first.</returns>
        private static bool CopyOrMoveFileWithUniqueName(string sourceFilePath, string destinationFilePath)
        {
            // Never allow this to happen if we are in test mode
            if (Globals.CurrentOperationMode == Globals.OperationMode.Simulation)
                return true;

            // Attempt the copy/move/link operation, retrying if the file is locked by another process. We only retry on specific lock violation errors (32 or 33).

            for (int attempt = 0; attempt <= LockRetries; attempt++)
            {
                bool canRetry = attempt < LockRetries;

                try
                {
                    CopyOrMoveFileUnderLock(sourceFilePath, destinationFilePath);
                    return true;
                }
                catch (FileNotFoundException)
                {
                    Logger.Write($"Skipped {sourceFilePath}: it no longer exists.");
                    return false;
                }
                catch (IOException ex) when (IsLockViolation(ex) && canRetry)
                {
                    Logger.Write($"{Path.GetFileName(sourceFilePath)} is locked ({ex.Message}). Retrying in {LockRetryDelayMs / 1000} s...", true);
                    Thread.Sleep(LockRetryDelayMs);
                }
                catch (Exception ex)
                {
                    Logger.Write($"Error {Globals.CopyModeText.ToLower(CultureInfo.CurrentCulture)} file {Path.GetFileName(sourceFilePath)}: {ex.Message}");
                    return false;
                }
            }

            return false;  // Not reached: the last try always returns from inside the loop
        }

        /// <summary>
        /// Looks through the names a file could have at the destination (name.ext, name (1).ext, name (2).ext and so on) for an
        /// existing file with the same content as the file being transferred. It stops at the first name that does not exist.
        /// </summary>
        /// <param name="directory">The destination directory to check for existing files.</param>
        /// <param name="name">The base name of the file (without extension).</param>
        /// <param name="ext">The file extension (including the dot).</param>
        /// <param name="comparePath">A file holding the content to look for: the source file, or the temporary file that has
        /// just been copied, moved or linked from it.</param>
        /// <param name="sourceHash">The hash of that content if it has already been calculated; otherwise null, and it is
        /// calculated from the comparePath file when the first existing file is found.</param>
        /// <returns>The path of the identical file, or null if there isn't one.</returns>
        private static string? FindIdenticalFile(string directory, string name, string ext, string comparePath, byte[]? sourceHash)
        {
            string candidatePath = Path.Combine(directory, name + ext);
            int number = 0;

            while (File.Exists(candidatePath))
            {
                // If the source hash hasn't been calculated yet, do it now.
                sourceHash ??= Hashing.ComputeFileHash(comparePath);

                if (Hashing.FilesAreEqual(comparePath, sourceHash, candidatePath))
                    return candidatePath;

                number++;
                candidatePath = Path.Combine(directory, $"{name} ({number}){ext}");
            }

            return null;
        }

        /// <summary>
        /// Returns the first name that is not yet used at the destination: name.ext, then name (1).ext, name (2).ext and so on.
        /// </summary>
        /// <param name="directory">The directory to check for existing files.</param>
        /// <param name="name">The base name of the file (without extension).</param>
        /// <param name="ext">The file extension (including the dot).</param>
        /// <returns>The full path of the first unused name.</returns>
        private static string FindFreeName(string directory, string name, string ext)
        {
            string candidatePath = Path.Combine(directory, name + ext);
            int number = 0;

            while (File.Exists(candidatePath))
            {
                number++;
                candidatePath = Path.Combine(directory, $"{name} ({number}){ext}");
            }

            return candidatePath;
        }

        /// <summary>
        /// Copies, moves or links the file to the destination folder, giving it a unique name.
        /// Before transferring the file, checks whether a file with the same name already exists and is a duplicate.
        /// This avoids unnecessary file operations when rerunning against an album that already contains most of the files.
        /// If no existing file is a match, transfers the file to a uniquely named temporary file - which lets threads
        /// working in the same album folder transfer files concurrently without waiting on each other.
        /// </summary>
        /// <param name="sourceFilePath">The path to the source file.</param>
        /// <param name="destinationFilePath">The path the file is meant to go to. If that name is taken by a different file, a numbered name is used instead.</param>
        private static void CopyOrMoveFileUnderLock(string sourceFilePath, string destinationFilePath)
        {
            string directory = Path.GetDirectoryName(destinationFilePath) ?? ".";
            string sourceDirectory = Path.GetDirectoryName(sourceFilePath) ?? ".";
            string name = Path.GetFileNameWithoutExtension(destinationFilePath);
            string ext = Path.GetExtension(destinationFilePath);

            byte[]? sourceHash = null;

            // If a file already exists at the destination path, compute the source file's hash to check for duplicates. We do this
            // now because hashing when it's local will be faster than hashing after it's been copied/moved to the destination, especially
            // if the destination is on a NAS.
            if (File.Exists(destinationFilePath))
            {
                // The in-album duplicate check in AlbumManager has already hashed some files with SHA, and that hash could be
                // reused here when -ha sha is set. It isn't, because duplicates are rare, so the saving would be small,
                // and the extra complexity isn't worth it.
                sourceHash = Hashing.ComputeFileHash(sourceFilePath);

                // Walk the existing names (name.ext, name (1).ext, ...) looking for a file identical to the source.
                string? identicalFile = FindIdenticalFile(directory, name, ext, sourceFilePath, sourceHash);
                if (identicalFile != null)
                {
                    // Same file already exists, so nothing needs to be transferred at all.
                    string relativeIdentical = Path.GetRelativePath(sourceDirectory, identicalFile);
                    Logger.Write($"Identical file already exists at {relativeIdentical}", true);
                    return;
                }
            }

            // Do the actual copy/move/link into a temp file whose name is unique per attempt. 

            string tempSuffix = Guid.NewGuid().ToString("N")[..16];  // 16 length hex, good enough
            string tempPath = Path.Combine(directory, $"{name}{ext}.{tempSuffix}.partial");

            try
            {
                switch (Globals.CurrentOperationMode)
                {
                    case Globals.OperationMode.Copy:
                        File.Copy(sourceFilePath, tempPath);
                        break;
                    case Globals.OperationMode.Move:
                        File.Move(sourceFilePath, tempPath);
                        break;
                    case Globals.OperationMode.HardSoftLink:
                        CreateHardLinkCrossPlatform(sourceFilePath, tempPath);
                        break;
                }
            }
            catch
            {
                // The transfer failed part-way, so remove the partial temp file and throw to report the error
                TryDelete(tempPath);
                throw;
            }

            // So the problem with parallel processing is that although we checked for an identical file before we
            // started transferring, another thread may have created a file with the same name while we were transferring.
            // (my head hurts)
            //
            // So we need to check again, this time holding a lock for the folder so nobody else can take the name, and then
            // rename our temp file to the first free name.

            object dirLock = Globals.PathLocks.GetOrAdd(directory.ToLowerInvariant(), _ => new object());

            lock (dirLock)
            {
                // The source may be gone by now (move mode), so compare using the temp file. If the earlier check never ran
                // (no file existed then) sourceHash is null and FindIdenticalFile hashes the temp file itself.
                string? identicalFile = FindIdenticalFile(directory, name, ext, tempPath, sourceHash);

                if (identicalFile != null)
                {
                    // Yay, parallel processing bites us in the arse. We just transferred a file that is identical to one that was
                    // created by another thread while we were transferring, so we need to clean up.

                    string relativeIdentical = Path.GetRelativePath(sourceDirectory, identicalFile);
                    Logger.Write($"Identical file already exists at {relativeIdentical}", true);

                    if (Globals.CurrentOperationMode == Globals.OperationMode.Move)
                    {
                        try
                        {
                            // Move the temp file back to the source path, overwriting it if necessary. This is a bit of a hack, but
                            // it keeps the source file from being lost.
                            File.Move(tempPath, sourceFilePath, true);
                        }
                        catch (Exception)
                        {
                            // Tidy up as best we can
                            TryDelete(tempPath);
                        }
                    }
                    else
                    {
                        // Tidy up as best we can
                        TryDelete(tempPath);
                    }
                    return;
                }

                // No identical file, so take the first free name
                string freePath = FindFreeName(directory, name, ext);

                string relativeDestination = Path.GetRelativePath(sourceDirectory, freePath);
                Logger.Write($"{Globals.CopyModeText} {sourceFilePath} -> {relativeDestination}", true);

                try
                {
                    File.Move(tempPath, freePath);
                }
                catch
                {
                    TryDelete(tempPath);
                    throw;
                }
            }
        }

        /// <summary>
        /// Deletes a file, ignoring any failure. Used to remove a temporary file after a failed copy or move.
        /// </summary>
        /// <param name="path">The file to delete.</param>
        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
                // Not much we can do, so ignore it
            }
        }

        /// <summary>
        /// Removes invalid characters and extra whitespace so that the text can be a folder name.
        /// </summary>
        /// <param name="input">The text to turn into a folder name.</param>
        /// <returns>The text without invalid file name characters, trimmed, with each run of spaces reduced to one.</returns>
        public static string SanitiseForFolderName(string input)
        {
            var invalidChars = Path.GetInvalidFileNameChars();
            var withoutInvalidChars = new StringBuilder(input.Length);

            // Walk through each letter, and if it's not an invalid character, add it to the new string
            foreach (char c in input)
                if (!invalidChars.Contains(c))
                    withoutInvalidChars.Append(c);

            // Cast to string and trim whitespace from the start and end
            string cleaned = withoutInvalidChars.ToString().Trim();

            // Collapse whitespace
            while (cleaned.Contains("  ", StringComparison.Ordinal))
                cleaned = cleaned.Replace("  ", " ");

            return cleaned;
        }

        /// <summary>
        /// Creates a hard link between two files, on Windows or on a Unix-like system. If the hard link cannot be
        /// made, a symbolic link is made instead. Throws an IOException if both fail, and a PlatformNotSupportedException
        /// on any other operating system.
        /// </summary>
        /// <param name="source">The existing file to link to.</param>
        /// <param name="destination">The path of the new link.</param>
        private static void CreateHardLinkCrossPlatform(string source, string destination)
        {
            try
            {
                // Resolve to absolute paths
                string srcFull = Path.GetFullPath(source);
                string dstFull = Path.GetFullPath(destination);

                if (OperatingSystem.IsWindows())
                {
                    if (!NativeMethods.CreateHardLink(dstFull, srcFull, IntPtr.Zero))
                    {
                        int linkErr = Marshal.GetLastWin32Error();
                        // Fallback to symbolic link (2 = file link, allowing creation without administrator rights when Developer Mode is on)
                        if (!NativeMethods.CreateSymbolicLink(dstFull, srcFull, 2))
                        {
                            int symErr = Marshal.GetLastWin32Error();
                            throw new IOException($"{srcFull}: hard link failed (error {linkErr}) and symbolic link failed (error {symErr}). Run as administrator, enable Developer Mode, or use a destination on the same volume as the source.");
                        }
                        Logger.Write($"Symlink fallback for {srcFull} → {dstFull} due to error {linkErr}", true);
                        Interlocked.Increment(ref _softLinksCreated);
                    }
                }
                else if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                {
                    if (NativeMethods.Link(srcFull, dstFull) != 0)
                    {
                        int linkErr = Marshal.GetLastPInvokeError();
                        // Fallback to symbolic link
                        if (NativeMethods.Symlink(srcFull, dstFull) != 0)
                        {
                            int symErr = Marshal.GetLastPInvokeError();
                            throw new IOException($"{srcFull}: hard link failed (errno {linkErr}) and symbolic link failed (errno {symErr}). Check permissions on the destination, or use a destination on the same volume as the source.");
                        }
                        Logger.Write($"Symlink fallback for {srcFull} → {dstFull} due to error {linkErr}", true);
                        Interlocked.Increment(ref _softLinksCreated);
                    }
                }
                else
                {
                    throw new PlatformNotSupportedException("Unsupported OS for hard linking.");
                }
            }
            catch (Exception ex)
            {
                Logger.Write($"Exception {ex.GetType().Name}: {ex.Message}", true);
                throw;
            }
        }

        /// <summary>
        /// Output to the console and logs a simulation of the albums that would be created and the files
        /// that would be moved, copied or linked into them, without actually performing any file operations.
        /// </summary>
        public static void LogSimulationPreview()
        {
            var albums = Globals.ImageMetadataList
                .GroupBy(x => x.AlbumName)
                .OrderBy(x => x.Key)
                .ToList();

            Logger.Write("-------------- Simulation preview: albums and files --------------");
            Logger.Write($"Found {GrammarHelper.Pluralise(Globals.ImageMetadataList.Count, "file", "files")} grouped into {GrammarHelper.Pluralise(albums.Count, "album", "albums")}.");

            foreach (var album in albums)
            {
                Logger.Write("");
                Logger.Write($"Album: \"{album.Key}\" ({GrammarHelper.Pluralise(album.Count(), "file", "files")})");

                foreach (var file in album)
                {
                    Logger.Write($"  {file.FileName} → {Path.GetFileName(file.FileName)}");
                }
            }
            Logger.Write("-------------- Simulation complete: no changes made --------------");
            Logger.Write($"Full details in: {Logger.LogFilePath}");
        }
    }
}
