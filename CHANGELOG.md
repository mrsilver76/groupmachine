# Version history

## 1.6.0 (12 December 2026)
- Duplicate files within the same album are now removed automatically, so a photo or video saved under different names only appears once. Added `-nd` (`--no-duplicate`) in the unlikely event that you want to turn this off.
- Fixed an issue where iPhone videos taken in another time zone weren't dated using their local time, which could put them in the wrong order or the wrong album.
- Changed `-np` as the shortened option for `--no-photo`, matching `-nv` for `--no-video`. `-npa` is the new shortened option for `--no-part`. 
- Windows users with Developer Mode turned on can now create soft links without triggering UAC.
- GroupMachine now needs the .NET 10 Runtime, as support for .NET 8 ended on 10th November 2026.
- Upgraded MetadataExtractor package from 2.9.3 to 2.10.0.
- Copying, moving and linking to network drives is faster and more robust. Locked files will be retried before failing and a failed copy/move won't crash or leave a broken file (that the next run incorrectly thinks is a duplicate).
- Fixed an issue where content with exactly the same date and time (to the second) wouldn't be consistently put in the same album. 
- Exit codes are now reported correctly, so scripts and scheduled jobs can reliably tell success from failure.  
- Fixed an issue with GeoNames searches which meant that content taken at high latitudes was not getting the full 10km search radius. Also fixed an issue where content taken near the 180° line wasn't finding places the other side of that line.
- `-df last` and `-dt last` now pick up from where the last run stopped successfully, so only new files are processed. A run with nothing new finishes correctly, instead of crashing.
- Simulation mode (`-s`) no longer creates the destination folder.
- Crashes no longer happen when the console has no width, or when output is redirected or piped, such as in a scheduled task.
- Fixed issues where the progress bar never made it to 100% when date filters were used, or the percentage bar went beyond 100% if files are added or increased in size during the scan.
- A multitude of parsing issues with command line options have been resolved, which caused either a crash or values being ignored. Numbers must now use a full-stop as the decimal separator.
- Folder names and paths are checked up front, so a name that cannot be used (such as `HH:mm`) is rejected before the scan starts. A destination inside a source folder is skipped, so earlier albums are not regrouped. Folders with capital letters in their paths are accepted on Linux and macOS.
- Unreadable subfolders (such as `System Volume Information`) are skipped with a warning rather than abandoning the whole folder. GroupMachine will now report how many files could not be read.
- Dates before 1990 (usually zero dates written by video editing tools) are now ignored. This prevents an album called "01 Jan 1904" being created.
- Location and date/time parsing is more accurate. Photos exactly on the zero lines and DMS coordinates (e.g. `48° 51' 30.1" N`) are now read correctly. Date and timestamp values are no longer mistaken for GPS positions. The EXIF `DateTime` field is now used for dating a photo.
- `-g` no longer stops with a misleading "wrong country" message when no content has any GPS data, and albums are named by date instead. GPS imputing is skipped when there is nothing to do, and is much faster when lots of files don't have GPS.
- The update check gives up after 5 seconds (instead of 100) when GitHub is down, and a damaged update file no longer crashes at the end of a run.
- Fixed a bug where the logs and settings weren't being kept in the right place on a fresh Linux account.
- Minor UI and documentation changes. Various items of code cleaned up.

## 1.5.1 (13 September 2026)
- Fixed a bug that caused GroupMachine to crash when trying to move (using `-m` or `--move`) content into a folder.
- Updated the documentation to put grouping, album naming, automation and changelog into separate files.
- Updated the documentation to describe the steps that GroupMachine takes when running.
- Fixed minor errors within the documentation.

## 1.5.0 (20 July 2026)

- Optimised GeoNames location loading by filtering unnecessary data before processing. This has dramatically reduced memory usage and improved performance, especially for large photo and video collections.
- Significantly improved album naming by changing the GeoNames lookup logic to introduce a clearer prioritisation order. Location searches now use four distance tiers that better reflect how people typically name places - prioritising spot features within 100m, local features within 1km, populated places within 10km, and finally the nearest appropriate location within 100km.
- Added support for selected hydrographic features such as seas, gulfs and straits as part of the final fallback, ensuring support for photos and videos taken on water.
- Changed the default precision level to 3 (detailed) to include spot features by default.
- Added support for processing HEIC, HEIF and AVIF images.
- Improved album date accuracy by checking additional EXIF and QuickTime metadata fields.
- Upgraded MetadataExtractor package from 2.8.1 to 2.9.3.
- Fixed a bug that incorrectly prevented videos from being grouped by location.
- Fixed a bug that incorrectly quoted command line options in logs.
- Fixed bug that prevented GeoNames from being used for video content only.
- Updated `-s` (`--simulate`) to display significantly more useful information in the terminal instead of only writing details to logs.
- Cleaned up a lot of formatting to the console.
- Updated `-h` (`--help`) output with more descriptive command information and improved formatting to respect terminal width.
- Significantly sped up file size scanning by running operations in parallel.
- Cleaned up code and fixed compiler warnings and recommendations.
- Updated documentation, especially around the Quick Start section and location naming behaviour.

## 1.4.0 (21 March 2026)
- Added support for extracting GPS metadata from videos - handles XMP, DMS, decimal and ISO 6709 formats commonly used by both iOS and Android.
- Improved progress bar accuracy - now calculated using bytes processed rather than files processed.
- Tidied up formatting of progress bar for better terminal compatibility.
- Updated default distance to 10km and default precision level to 2 for better album naming.
- Added checks to ensure invalid GPS data is not considered.
- Fixed a bug which meant that photos and videos were still scanned even if `-nv` and/or `-np` were used.
- Updated the publish script to use `--no-self-contained` as identified by dotnet/sdk#51888.
- Updated documentation and copyright.

## 1.3.0 (08 October 2025)
- Replaced `-p` (`--precise`) with new `-p` (`--precision`) to support three levels of album naming detail.
- Added progress bar for long running tasks; displays percentage complete and estimated time left.
- Updated GPL copyright version in comments to correctly reflect GNU GPL v2 (or later).
- Updated documentation.

## 1.2.0 (22 September 2025)
- Improved grouping by filling missing/invalid GPS data (*imputing*) with locations inferred from photos taken close in time.
- Moved content sorting by date earlier in the process to support imputing and improve debugging with logs.
- Added automatic detection of a safe number of parallel tasks based on CPU and storage type to prevent `SEHException` crashes on network drives.
- Added `-mp` (`--max-parallel`) option to allow users to override the default number of parallel copy, move, or link operations.
- Default hashing switched to CRC64-ECMA-FAST (64 KiB prefix) for much faster performance; accidental collisions remain rare.
- Added `-ha` (`--hash-algo`) to override the hashing algorithm with MD5 or SHA512 (SHA256 on 32-bit systems).
- Added file size comparison before hashing to further improve duplicate-checking speed.
- Fixed a bug where the last processed timestamp would be incorrectly updated to an earlier date.
- Tidied up logging and removed superfluous entries.
- Fixed a bug where the version checker formatted version numbers using .NET conventions instead of semantic versioning.
- Updated publishing powershell script to avoid hanging after first build has been completed. 

## 1.1.0 (12 September 2025)

- Added `-df` (`--date-from`) and `-dt` (`--date-to`) to define the photo date range.
- Added support for using `last` with both `-df` and `-dt`, allowing resuming of previous runs.
- Added `-xr` (`--exclude-recent`) to skip photos that would appear in future albums (using `-t` threshold).
- Added `-p` (`--prepend`) to prefix folder names; supports date formats and folder creation.
- Added `-nc` (`--no-check`) to disable GitHub version checking.
- Files with no location data are counted to highlight potential issues.
- New header displays all key configuration information.
- Added `-u` (`--unique`) to prevent existing album folders from being re-used when album names clash.
- Improved logger performance by keeping files open instead of repeatedly opening/closing.
- Split utility functions into static classes for clearer structure.
- Resolved all .NET code analysis warnings to standardize style and tidy the codebase.
- Added documentation on how GroupMachine can be used in an automated workflow.

## 1.0.0 (08 August 2025)

- 🏁 Declared as the first stable release.
- Enforced use of `-c` (`--copy`), `-m` (`--move`), or `-l` (`--link`) to specify the copy mode.
- Added `-l` (`--link`) option for hard linking, falling back to soft links on failure.
- Added `-p` (`--precise`) to enable precise location names (e.g. stations, parks, landmarks, etc.) in album titles.
- Added `-nr` (`--no-range`) to show only the first date in folder names that span multiple days.
- Added `-np` (`--no-part`) to suppress part number suffixes.
- Changed album title logic: dropped popularity sorting; locations now kept in time order with the least-used removed.
- Updated `-s` (`--simulate`) to show the destination folder structure.
- Refactored the _"(part x)"_ numbering logic to ignore existing folders on disk, relying on date suffixes for uniqueness.
- Switched to SHA512 for identical file checks on 64-bit processors, 32-bit processors continue to use SHA256.
- Removed `-u` (`--unique`) check due to poor performance and limited value.
- Logger now includes OS details to assist with debugging.
- Re-ordered command-line arguments and grouped them into logical sections.
- Cleaned up various pieces of code (analyzer suggestions regarding naming, simplifications, and style)

## 0.9.0 (22 July 2025)
- Initial release.
