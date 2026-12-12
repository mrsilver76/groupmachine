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

namespace GroupMachine
{
    /// <summary>
    /// The entry point of the application. Loads the settings, parses the command line, scans for media files,
    /// groups them into albums (named from a GeoNames database if one is given) and organises them into album
    /// folders. The exit code is 0 on success and 1 if a critical step, such as creating the album folders, fails.
    /// </summary>
    internal sealed class Program
    {
        /// <summary>
        /// Runs the whole process, from reading the command line to organising the files.
        /// </summary>
        /// <param name="args">The command-line arguments.</param>
        /// <returns>0 on success, or 1 if the run failed.</returns>
        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            // Initialise logging first, so that anything that goes wrong afterwards is recorded
            string logFolder = Path.Combine(Globals.AppDataPath, "Logs");
            try
            {
                Logger.Initialise(logFolder);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR: Cannot open the log file in '{logFolder}': {ex.Message}");
                return 1;
            }

            Logger.Write("GroupMachine started.", true);

            try
            {
                // Get the timestamp of the last processed file (used by "-df last" and "-dt last")
                Globals.GetLastProcessedTimestamp();

                // Parse command line arguments and set global settings accordingly
                CommandLineParser.ParseArguments(args);

                // Display a header with some setting information
                ConsoleOutput.ShowHeader();

                // Start processing photo and videos
                if (!MediaScanner.ScanFolders())
                    return 0;

                // Name albums by location, unless no GeoNames database was given or no file has usable GPS data
                if (string.IsNullOrEmpty(Globals.GeonamesDatabase))
                    Logger.Write("No GeoNames database found; location-based album naming disabled.", true);
                else if (!Globals.ImageMetadataList.Any(x => x.HasLocation))
                    Logger.Write("No GPS data found in any photo or video; location-based album naming disabled.");
                else
                {
                    Globals.GeoNamesLookup = new GeoNamesLookup();
                    if (!Globals.GeoNamesLookup.LoadFromFile(Globals.GeonamesDatabase))
                        return 1;

                    // Now enrich the location data
                    MediaScanner.EnrichLocations();
                }

                // Impute missing/invalid location data
                MediaMetadataExtractor.ImputeMissingLocationData();

                // Build the albums based on the scanned media
                AlbumManager.BuildAlbums();

                // Number of files that failed to process (always 0 in simulation mode)
                int failures = 0;

                // In simulation mode, log a preview of what would happen
                if (Globals.CurrentOperationMode == Globals.OperationMode.Simulation)
                    MediaProcessor.LogSimulationPreview();
                else  // not simulating
                {
                    // Create the album folders based on the unique album names
                    if (!MediaProcessor.CreateAlbumFolders())
                    {
                        Logger.Write("Failed to create one or more album folders. Exiting.");
                        return 1;
                    }

                    // Move or copy the items to their respective album folders
                    failures = MediaProcessor.ProcessMedia();
                }

                // Report that we're finished
                Logger.Write("GroupMachine finished.");

                // Check for updates
                ConsoleOutput.CheckLatestRelease();

                // Exit with 1 if any file failed. This allows batch files to detect failures.
                if (failures > 0)
                    return 1;

                // Everything succeeded, exit with 0
                return 0;
            }
            catch (Exception ex)
            {
                // The log is the only record of a scheduled run, so say what happened and fail
                Logger.Write($"ERROR: Unexpected failure: {ex.Message} (details are in the log: {Logger.LogFilePath})");
                Logger.Write($"Unexpected failure details: {ex}", true);
                return 1;
            }
        }
    }
}
