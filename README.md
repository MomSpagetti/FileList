# FileList

FileList makes a text file that lists the files on the drives and folders that you select. You can give this list to an AI assistant, such as Claude. The assistant can then help you find files without access to them.

FileList only reads names, sizes and dates. It does not open, change or delete your files.

## How to use it

1. Double-click `FileList.exe`.
2. Select the drives. **Select all** selects or clears all of them.
3. To list one folder only, click **Add one folder...**. FileList then clears the drive that holds this folder.
4. Click **Browse...** and select where to save the `.txt` file.
5. Click **Make list**.

FileList remembers your drives, folders, checkbox and save location for the next time. Each Windows user has separate settings. To remove a folder that you added, click it and then click **Remove folder**.

## What is in the list

- **Part 1:** A summary of the top folders: number of files, total size and newest file.
- **Part 2:** All files, grouped by folder: name, size in bytes and date changed. Empty folders are shown also.
- **Part 3:** The folders that are not in the list.

The top of the list shows the computer name. For network drives, it also shows the server path.

## What "Skip Windows and program files" does

It skips Windows, Program Files, ProgramData, AppData, the Recycle Bin, `.git`, `node_modules` and `DfsrPrivate` folders. In your user folder, it skips folders that start with a dot, such as `.vscode`. It also skips small system files, such as `Thumbs.db`. Part 3 shows each folder that was skipped.

## Privacy

File names can contain private data. Read the list before you share it.

## Settings

The settings are in `%APPDATA%\FileList\settings.txt`. To go back to the first settings, close FileList and delete that file.

## How to get the newest version

Close FileList first. Then, in PowerShell, go to the FileList folder and use:

```
git pull
```

## What you need

- Windows 10 or Windows 11
- No installation

## Good to know

- Windows can show a "Windows protected your PC" message, because the program has no digital signature. Click **More info**, then **Run anyway**.
- Windows does not let all users read all folders. Part 3 shows the folders that FileList could not read.

## How to build it

The full source code is in `FileList.cs`. Windows already has the compiler:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe FileList.cs
```
