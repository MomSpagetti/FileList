// FileList - makes a text file that lists every file on the drives you select.
// It only reads file names. It does not open, change or delete your files.
//
// Build on any Windows PC (no install necessary):
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe FileList.cs

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("FileList")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2")] // lets Windows use long paths

class DriveItem
{
    public string Root;
    public string Text;
    public override string ToString() { return Text; }
}

class MainForm : Form
{
    CheckedListBox driveList = new CheckedListBox();
    TextBox pathBox = new TextBox();
    Button browseButton = new Button();
    Button startButton = new Button();
    Label status = new Label();
    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

    // Shared with the worker thread.
    volatile bool running, stop;
    long fileCount;

    MainForm()
    {
        Text = "FileList";
        ClientSize = new Size(440, 330);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        Label l1 = new Label();
        l1.Text = "1. Select the drives:";
        l1.SetBounds(12, 12, 410, 18);

        driveList.SetBounds(12, 32, 416, 160);
        driveList.CheckOnClick = true;
        driveList.IntegralHeight = false;

        Label l2 = new Label();
        l2.Text = "2. Save the list to:";
        l2.SetBounds(12, 204, 410, 18);

        pathBox.SetBounds(12, 224, 326, 24);
        pathBox.Text = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "FileList.txt");

        browseButton.Text = "Browse...";
        browseButton.SetBounds(346, 222, 82, 26);
        browseButton.Click += delegate { Browse(); };

        startButton.Text = "Make list";
        startButton.SetBounds(12, 262, 110, 30);
        startButton.Click += delegate { if (running) stop = true; else Start(); };

        status.Text = "Ready.";
        status.SetBounds(12, 302, 416, 18);

        Controls.AddRange(new Control[] {
            l1, driveList, l2, pathBox, browseButton, startButton, status });
        AcceptButton = startButton;

        timer.Interval = 250;
        timer.Tick += delegate {
            status.Text = "Working... " + Interlocked.Read(ref fileCount).ToString("N0") + " files";
        };

        LoadDrives();
    }

    void LoadDrives()
    {
        foreach (DriveInfo d in DriveInfo.GetDrives())
        {
            DriveItem item = new DriveItem();
            item.Root = d.Name;
            item.Text = d.Name + "   " + d.DriveType;
            // Do not ask a network drive for its label: a disconnected one can freeze the window.
            if (d.DriveType != DriveType.Network)
            {
                try
                {
                    if (!d.IsReady) item.Text += "   (empty)";
                    else if (d.VolumeLabel != "") item.Text += "   " + d.VolumeLabel;
                }
                catch (Exception) { }
            }
            driveList.Items.Add(item, d.DriveType == DriveType.Fixed);
        }
    }

    void Browse()
    {
        using (SaveFileDialog dlg = new SaveFileDialog())
        {
            dlg.Filter = "Text file (*.txt)|*.txt";
            dlg.DefaultExt = "txt";
            dlg.OverwritePrompt = false; // Start() asks
            try
            {
                dlg.InitialDirectory = Path.GetDirectoryName(pathBox.Text);
                dlg.FileName = Path.GetFileName(pathBox.Text);
            }
            catch (ArgumentException) { }
            if (dlg.ShowDialog(this) == DialogResult.OK) pathBox.Text = dlg.FileName;
        }
    }

    void Start()
    {
        List<string> roots = new List<string>();
        foreach (DriveItem item in driveList.CheckedItems) roots.Add(item.Root);
        if (roots.Count == 0) { Tell("Select one or more drives."); return; }

        string path = pathBox.Text.Trim().Trim('"');
        StreamWriter writer;
        try
        {
            if (!Path.IsPathRooted(path)) { Tell("Use Browse to select where to save the list."); return; }
            if (!path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) path += ".txt";
            pathBox.Text = path;
            if (File.Exists(path) && MessageBox.Show(this,
                    "This file already exists:\n" + path + "\n\nReplace it?", "FileList",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            writer = new StreamWriter(path, false, new UTF8Encoding(true));
        }
        catch (Exception ex) { Tell("Cannot save to that location.\n\n" + ex.Message); return; }

        fileCount = 0;
        stop = false;
        SetRunning(true);

        Thread worker = new Thread(delegate() {
            string message;
            try
            {
                using (writer) message = WriteList(roots, writer);
            }
            catch (Exception ex) { message = "The list is not complete.\n\n" + ex.Message; }
            try
            {
                BeginInvoke((MethodInvoker)delegate {
                    SetRunning(false);
                    status.Text = message.Split('\n')[0];
                    Tell(message + "\n\n" + path);
                });
            }
            catch (InvalidOperationException) { } // the window is closed
        });
        worker.IsBackground = true;
        worker.Start();
    }

    void SetRunning(bool on)
    {
        running = on;
        timer.Enabled = on;
        startButton.Text = on ? "Stop" : "Make list";
        driveList.Enabled = pathBox.Enabled = browseButton.Enabled = !on;
    }

    void Tell(string message) { MessageBox.Show(this, message, "FileList"); }

    string WriteList(List<string> roots, StreamWriter writer)
    {
        List<string> skipped = new List<string>();
        writer.WriteLine("FileList   " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));

        foreach (string root in roots)
        {
            if (stop) break;
            writer.WriteLine();
            writer.WriteLine("=== " + root + " ===");

            List<string> folders = new List<string>(); // folders still to read, next one last
            folders.Add(root);
            while (folders.Count > 0 && !stop)
            {
                string folder = folders[folders.Count - 1];
                folders.RemoveAt(folders.Count - 1);
                List<string> files = new List<string>();
                List<string> subfolders = new List<string>();
                try
                {
                    foreach (FileSystemInfo entry in Open(folder).EnumerateFileSystemInfos())
                    {
                        if (stop) break;
                        string full = Path.Combine(folder, entry.Name);
                        if ((entry.Attributes & FileAttributes.Directory) == 0)
                        {
                            files.Add(full);
                            Interlocked.Increment(ref fileCount);
                        }
                        else if ((entry.Attributes & FileAttributes.ReparsePoint) == 0 || !IsLink(full))
                            subfolders.Add(full);
                    }
                }
                catch (UnauthorizedAccessException) { skipped.Add(folder); }
                catch (System.Security.SecurityException) { skipped.Add(folder); }
                catch (IOException) { skipped.Add(folder); }

                files.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string file in files) writer.WriteLine(file);
                subfolders.Sort(StringComparer.OrdinalIgnoreCase);
                subfolders.Reverse();
                folders.AddRange(subfolders);
            }
        }

        writer.WriteLine();
        writer.WriteLine("Total files: " + fileCount);
        if (skipped.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Folders that could not be read: " + skipped.Count);
            foreach (string s in skipped) writer.WriteLine(s);
        }
        if (stop) writer.WriteLine("STOPPED BY USER. THIS LIST IS NOT COMPLETE.");

        string result = (stop ? "Stopped. The list is not complete." : "The list is complete.")
            + "\nFiles: " + fileCount.ToString("N0");
        if (skipped.Count > 0)
            result += "\nFolders that could not be read: " + skipped.Count.ToString("N0")
                + " (see the end of the list)";
        return result;
    }

    static bool OnWindows { get { return Path.DirectorySeparatorChar == '\\'; } }

    // The \\?\ prefix lets Windows read paths longer than 260 characters.
    static string LongPath(string path)
    {
        return OnWindows && !path.StartsWith(@"\\") ? @"\\?\" + path : path;
    }

    static DirectoryInfo Open(string folder)
    {
        try { return new DirectoryInfo(LongPath(folder)); }
        catch (ArgumentException) { return new DirectoryInfo(folder); }
        catch (NotSupportedException) { return new DirectoryInfo(folder); }
    }

    // True for shortcuts to a different folder (junctions, symbolic links), which could loop forever.
    // False for OneDrive folders, which look almost the same but hold real files.
    static bool IsLink(string folder)
    {
        if (!OnWindows) return true;
        FindData data;
        IntPtr handle = FindFirstFile(LongPath(folder), out data);
        if (handle == new IntPtr(-1)) return true;
        FindClose(handle);
        return (data.ReparseTag & 0x20000000) != 0;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FindData
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint SizeHigh, SizeLow, ReparseTag, Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindFirstFileW")]
    static extern IntPtr FindFirstFile(string path, out FindData data);

    [DllImport("kernel32.dll")]
    static extern bool FindClose(IntPtr handle);

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}
