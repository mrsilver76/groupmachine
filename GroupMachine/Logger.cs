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
    /// Simple application logger that writes timestamped messages to a daily rotating log. Logs older than
    /// 14 days are automatically deleted. The logger also writes messages to the console.
    /// </summary>
    internal static class Logger
    {
        /// <summary>Writer for today's log file, or null when the logger is not open.</summary>
        private static StreamWriter? _writer;

        /// <summary>True once Initialise has opened the log file, until the logger is closed.</summary>
        private static bool _initialised;

        /// <summary>Stops two threads using the log file at the same time.</summary>
        private static readonly Lock _lock = new();

        /// <summary>Path to the current log file.</summary>
        public static string? LogFilePath { get; private set; }

        /// <summary>
        /// Creates the log folder if needed, opens today's log file and deletes logs older than 14 days. Does
        /// nothing if the logger is already initialised. Throws an ArgumentException if the path is empty.
        /// </summary>
        /// <param name="logFolderPath">The folder that holds the log files.</param>
        public static void Initialise(string logFolderPath)
        {
            lock (_lock)
            {
                if (_initialised)
                    return;

                if (string.IsNullOrEmpty(logFolderPath))
                    throw new ArgumentException("logFolderPath cannot be null or empty", nameof(logFolderPath));

                Directory.CreateDirectory(logFolderPath);

                foreach (var file in Directory.GetFiles(logFolderPath, "*.log"))
                {
                    DateTime lastModified = File.GetLastWriteTime(file);
                    if ((DateTime.Now - lastModified).TotalDays > 14)
                        File.Delete(file);
                }

                string logFileName = $"log-{DateTime.Now:yyyy-MM-dd}.log";
                LogFilePath = Path.Combine(logFolderPath, logFileName);

                _writer = new StreamWriter(new FileStream(LogFilePath, FileMode.Append, FileAccess.Write, FileShare.Read))
                {
                    AutoFlush = true
                };

                AppDomain.CurrentDomain.ProcessExit += (_, __) => Shutdown();
                Console.CancelKeyPress += (_, e) =>
                {
                    Write("CTRL+C pressed, shutting down...");
                    Shutdown();
                    e.Cancel = false;
                };
                AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
                {
                    // Record why we crashed (the log is the only record in scheduled or unattended use)
                    Write($"Unhandled exception: {e.ExceptionObject}", true);

                    // Make sure that the cursor is visible again if we crash
                    if (!Console.IsOutputRedirected)
                        Console.CursorVisible = true;
                };

                _initialised = true;
            }
        }

        /// <summary>
        /// Writes a message to the log file and optionally to the console. The message is timestamped with the current date and time.
        /// Throws an InvalidOperationException if the logger has not been initialised.
        /// </summary>
        /// <param name="message">The message text to be logged.</param>
        /// <param name="logOnly">True to write to the log file only; false to write to the console as well.</param>
        public static void Write(string message, bool logOnly = false)
        {
            lock (_lock)
            {
                if (_writer == null)
                    throw new InvalidOperationException("Logger not initialised. Call Logger.Initialise() first.");

                string tsDate = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string tsTime = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                string logEntry = $"[{tsDate} {tsTime}] {message}";

                _writer.WriteLine(logEntry);
                if (!logOnly)
                    Console.WriteLine($"[{tsTime}] {message}");
            }
        }

        /// <summary>
        /// Close the log file cleanly. Called automatically on process exit and CTRL+C, so marked
        /// as private since it doesn't really need to be called explicitly.
        /// </summary>
        private static void Shutdown()
        {
            // Restore the console cursor visibility (not possible when output is redirected)
            if (!Console.IsOutputRedirected)
                Console.CursorVisible = true;

            lock (_lock)
            {
                _writer?.Dispose();
                _writer = null;
                _initialised = false;
            }
        }
    }
}