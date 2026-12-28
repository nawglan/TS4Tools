namespace TS4Tools.UI.Services;

/// <summary>
/// The folder of the files of external edits: the file of one run of the text editor, the hex editor or a helper,
/// the copy of data that a helper returned and that was not applied (<see cref="ExternalEditFile"/>), and the file of
/// the hex editor of a row of the property grid (<c>BinaryPropertyEditorControl.RunHexEditAsync</c>). The folder
/// is <c>&lt;Documents&gt;/TS4Tools/Edits</c>. A file that holds no edit that was not applied is deleted after the
/// run. When that delete fails (a sync client holds the file), the application deletes the file again when the
/// window closes, unless the program wrote to it since or its write time cannot be read. When that delete has not
/// ended when the window closes, the application does the same delete again then, with no look at the write time.
/// The file of a helper run that returned changed data is the exception: it is deleted, in each of these cases, only
/// while it has the write time of the read of its data (<see cref="ExternalEditFileCleanup"/>). Other files stay in the folder: a kept edit, the file of a run that did
/// not end (the window closed while the program was open, or the application or the computer stopped), the file of
/// the hex editor of a row when the hex editor gave the file to a program that the application could not wait for
/// (that program can still have the file open), the file of a helper run whose changed data was neither applied nor
/// declined and could not be stored in a copy, when its delete failed (it can be the only copy of that data), a file
/// that the application could not delete and that the program wrote to later or whose write time it could not read,
/// and a file that the application could
/// not delete at the close of the window either. The application never deletes these files. The user can delete them.
/// </summary>
/// <remarks>
/// <para>
/// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 126 and 209 (the file of a helper and
/// of the hex and text editor of a resource is in <c>Path.GetTempPath()</c>). The preview file of Open in Text Editor
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1215-1218) is not one of these files: it holds no edit, and it
/// stays in the temporary folder.
/// </para>
/// <para>
/// Planned difference from legacy: legacy writes these files to the temporary folder of the system. This code writes
/// them to a folder of the application below the Documents folder of the user. The system can clear the temporary
/// folder, and a kept file holds work of the user that the application never deletes. A fixed folder also lets the
/// user find a kept file again after the status message is gone (Tools > Open Kept Edits Folder). The owner decided
/// this in issue #179 (DECISIONS.md, D-0013).
/// </para>
/// <para>
/// The temporary folder stays the fallback, so that an edit never fails because of the new folder: the system gives
/// no Documents folder, the folder cannot be created (<see cref="ForRunAsync"/>), or a file cannot be written in it
/// (<see cref="WriteNewFileAsync"/>). The choice is made once for each run of an edit, when its file is written.
/// </para>
/// </remarks>
internal static class ExternalEditFolder
{
    /// <summary>The name of the folder of kept edits in the folder <see cref="UserDataFolder.AppFolderName"/>.</summary>
    internal const string FolderName = "Edits";

    /// <summary>
    /// The sentence that each text about a file that stays in its folder has at its end: it names the command that
    /// leads back to the file (issue #377). One constant, so that the texts cannot differ. The texts are the status
    /// and the notice of a kept edit (<c>... kept: &lt;path&gt;. </c> and then this sentence), the status of a file
    /// of an editor or a helper that was kept because it can hold changes
    /// (<c>MainWindowViewModel.MaybeKeptMessage</c>), the notice of the hex editor of a row that started no program
    /// to wait for, and the question of a close of the window while a program is open. It has no dot at its end, as
    /// a status line has none.
    /// </summary>
    /// <remarks>
    /// The sentence does not say that the command opens the folder of the file. A kept file is in the temporary folder
    /// when the folder of kept edits took no file, and the command then opens the folder of kept edits when that one
    /// exists, and its status names the temporary folder and the count of such files there.
    /// </remarks>
    internal const string KeptFileHint = "Find it later with Tools > Open Kept Edits Folder";

    /// <summary><see cref="KeptFileHint"/> for a text about two or more files.</summary>
    internal const string KeptFilesHint = "Find them later with Tools > Open Kept Edits Folder";

    /// <summary>
    /// The folder of kept edits, <c>&lt;Documents&gt;/TS4Tools/Edits</c>, or null when the system gives no Documents
    /// folder. The folder can be missing: <see cref="ForRunAsync"/> creates it.
    /// </summary>
    /// <param name="fileSystem">The file system, which gives the Documents folder.</param>
    internal static string? Of(IFileSystemService fileSystem)
    {
        var documents = fileSystem.GetDocumentsPath();
        return string.IsNullOrWhiteSpace(documents)
            ? null
            : fileSystem.CombinePath(documents, UserDataFolder.AppFolderName, FolderName);
    }

    /// <summary>
    /// The folder for the file of one run of an external edit: the folder of kept edits, which this call creates when
    /// it is missing, or the temporary folder of the system when there is no Documents folder or the create fails.
    /// The create runs off the calling thread (<see cref="IFileSystemService.CreateDirectoryAsync"/>): the Documents
    /// folder can be a network share or a cloud folder, and a share that does not answer must not freeze the window.
    /// </summary>
    /// <param name="fileSystem">The file system.</param>
    /// <returns>The folder. It exists, unless the temporary folder of the system is gone.</returns>
    internal static async Task<string> ForRunAsync(IFileSystemService fileSystem)
    {
        if (Of(fileSystem) is not { } folder) return fileSystem.GetTempPath();
        try
        {
            await fileSystem.CreateDirectoryAsync(folder);
            return folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException)
        {
            // A file with the name of the folder, no permission, a read-only drive, a Documents folder that a
            // security setting protects (Windows "Controlled folder access"), or a path that the system refuses.
            return fileSystem.GetTempPath();
        }
    }

    /// <summary>
    /// Writes the data of an external edit to a new file named <paramref name="fileName"/> in the folder of
    /// <see cref="ForRunAsync"/>. When the write in the folder of kept edits fails, the file that it left is deleted
    /// and the data goes to a file of the same name in the temporary folder of the system. Each step runs off the
    /// calling thread.
    /// </summary>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="fileName">The name of the file (<see cref="ExternalEditFile.NewName"/>).</param>
    /// <param name="data">The data. It must not change until the returned task ends.</param>
    /// <param name="beforeWrite">Gets the path before each write, so that a caller that must delete the file after a
    /// failure knows it; null for none.</param>
    /// <param name="cleanup">Deletes the file that a failed write in the folder of kept edits left, and deletes it
    /// again when the window closes if that delete failed or has not ended then (issue #377); null deletes it with
    /// <paramref name="fileSystem"/> alone.</param>
    /// <returns>The path of the written file.</returns>
    /// <exception cref="IOException">The write in the temporary folder failed too.</exception>
    /// <exception cref="UnauthorizedAccessException">The write in the temporary folder failed too.</exception>
    internal static async Task<string> WriteNewFileAsync(IFileSystemService fileSystem, string fileName,
        ReadOnlyMemory<byte> data, Action<string>? beforeWrite = null, ExternalEditFileCleanup? cleanup = null)
    {
        var folder = await ForRunAsync(fileSystem);
        var temp = fileSystem.GetTempPath();
        var path = fileSystem.CombinePath(folder, fileName);
        if (folder != temp)
        {
            try
            {
                beforeWrite?.Invoke(path);
                await fileSystem.WriteAllBytesAsync(path, data);
                return path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The folder exists but takes no new file (full drive, no permission). A part of the data can be in
                // the file, and the file holds no edit: it goes.
                await (cleanup?.DeleteAsync(fileSystem, path) ?? fileSystem.DeleteFileAsync(path));
                path = fileSystem.CombinePath(temp, fileName);
            }
        }

        beforeWrite?.Invoke(path);
        await fileSystem.WriteAllBytesAsync(path, data);
        return path;
    }
}
