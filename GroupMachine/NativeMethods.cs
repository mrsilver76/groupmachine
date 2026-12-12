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

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroupMachine
{
    /// <summary>
    /// Platform-specific P/Invoke declarations for creating hard links and symbolic links.
    /// </summary>
    internal static partial class NativeMethods
    {
        /// <summary>On Windows, creates a hard link to an existing file.</summary>
        /// <param name="lpFileName">The path of the new link.</param>
        /// <param name="lpExistingFileName">The path of the existing file.</param>
        /// <param name="lpSecurityAttributes">Reserved. Pass IntPtr.Zero.</param>
        /// <returns>True if the link was created.</returns>
        [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW",
            SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        [SupportedOSPlatform("windows")]
        [return: MarshalAs(UnmanagedType.Bool)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial bool CreateHardLink(
            string lpFileName,
            string lpExistingFileName,
            IntPtr lpSecurityAttributes);

        /// <summary>On Windows, creates a symbolic link to a file or folder.</summary>
        /// <param name="lpSymlinkFileName">The path of the new link.</param>
        /// <param name="lpTargetFileName">The path the link points to.</param>
        /// <param name="dwFlags">0 for a link to a file, 1 for a link to a folder.</param>
        /// <returns>True if the link was created.</returns>
        [LibraryImport("kernel32.dll", EntryPoint = "CreateSymbolicLinkW",
            SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        [SupportedOSPlatform("windows")]
        [return: MarshalAs(UnmanagedType.U1)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial bool CreateSymbolicLink(
            string lpSymlinkFileName,
            string lpTargetFileName,
            uint dwFlags);

        /// <summary>On Linux and macOS, creates a hard link to an existing file.</summary>
        /// <param name="existing">The path of the existing file.</param>
        /// <param name="new">The path of the new link.</param>
        /// <returns>0 if the link was created, or -1 if it failed.</returns>
        [LibraryImport("libc", EntryPoint = "link",
            SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        [SupportedOSPlatform("linux")]
        [SupportedOSPlatform("macos")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static partial int Link(string existing, string @new);

        /// <summary>On Linux and macOS, creates a symbolic link to a file or folder.</summary>
        /// <param name="target">The path the link points to.</param>
        /// <param name="linkpath">The path of the new link.</param>
        /// <returns>0 if the link was created, or -1 if it failed.</returns>
        [LibraryImport("libc", EntryPoint = "symlink",
            SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        [SupportedOSPlatform("linux")]
        [SupportedOSPlatform("macos")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static partial int Symlink(string target, string linkpath);
    }
}
