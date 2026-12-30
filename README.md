# FileList

FileList makes a text file. The text file shows every file on the drives that you select.

FileList only reads file names. It does not open, change or delete your files.

## How to use it

1. Download `FileList.exe`.
2. Double-click `FileList.exe`.
3. Select the drives.
4. Click **Browse...** and select where to save the `.txt` file.
5. Click **Make list**.

## What you need

- Windows 10 or Windows 11
- No installation

## Good to know

- Windows can show a "Windows protected your PC" message, because the program has no paid signature. Click **More info**, then **Run anyway**.
- Windows does not let all users read all folders. The end of the list shows the folders that FileList could not read.

## How to build it

The full source code is in `FileList.cs`. Windows already has the compiler:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe FileList.cs
```
