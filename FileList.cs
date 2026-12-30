// FileList - makes a text file that lists the files on the drives and folders you select.
// It only reads names, sizes and dates. It does not open, change or delete your files.
// It remembers your choices in %APPDATA%\FileList\settings.txt (one file for each Windows user).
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
[assembly: System.Reflection.AssemblyVersion("2.2.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2")] // lets Windows use long paths

// One line in the window: a drive or a folder.
class Source
{
    public string Path;
    public string Info;
    public bool IsFolder; // added by the user
    public override string ToString() { return Path + "   " + Info; }
}

// Totals for one folder and everything in it. Used for the summary.
class Total
{
    public Total Parent;
    public string Path;
    public int Level;
    public long Files, Bytes;
    public DateTime Newest;
    public int Inside; // number of folders directly inside
}

class Folder
{
    public string Path;
    public int Level; // 0 = the drive or folder that the user selected
    public Total Total;
}

class MainForm : Form
{
    const string Title = "FileList 2.2";
    const int SummaryLevels = 2;
    const int SummaryLimit = 50;

    CheckBox selectAll = new CheckBox();
    CheckedListBox sources = new CheckedListBox();
    Button addButton = new Button();
    Button removeButton = new Button();
    CheckBox skipSystem = new CheckBox();
    TextBox pathBox = new TextBox();
    Button browseButton = new Button();
    Button startButton = new Button();
    Label status = new Label();
    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

    // Drives from the settings file: true = selected. Also keeps drives that are not connected now.
    Dictionary<string, bool> savedDrives = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

    // Shared with the worker thread.
    volatile bool running, stop;
    long fileCount;

    MainForm()
    {
        Text = Title;
        ClientSize = new Size(460, 412);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        Label l1 = new Label();
        l1.Text = "1. Select the drives:";
        l1.SetBounds(12, 14, 300, 18);

        selectAll.Text = "Select all";
        selectAll.SetBounds(366, 10, 84, 22);
        selectAll.Click += delegate {
            bool on = selectAll.Checked;
            for (int i = 0; i < sources.Items.Count; i++) sources.SetItemChecked(i, on);
            selectAll.Checked = on;
        };

        sources.SetBounds(12, 34, 436, 160);
        sources.CheckOnClick = true;
        sources.IntegralHeight = false;
        sources.HorizontalScrollbar = true;
        sources.ItemCheck += delegate(object sender, ItemCheckEventArgs e) {
            // This event comes before the change, so count the change here.
            int count = sources.CheckedItems.Count;
            if (e.NewValue != e.CurrentValue) count += e.NewValue == CheckState.Checked ? 1 : -1;
            selectAll.Checked = count == sources.Items.Count;
        };

        addButton.Text = "Add one folder...";
        addButton.SetBounds(12, 202, 120, 26);
        addButton.Click += delegate { AddFolder(); };

        removeButton.Text = "Remove folder";
        removeButton.SetBounds(140, 202, 120, 26);
        removeButton.Enabled = false;
        removeButton.Click += delegate { sources.Items.Remove(sources.SelectedItem); UpdateButtons(); };
        sources.SelectedIndexChanged += delegate { UpdateButtons(); };

        skipSystem.Text = "Skip Windows and program files";
        skipSystem.Checked = true;
        skipSystem.SetBounds(14, 236, 400, 22);

        Label l2 = new Label();
        l2.Text = "2. Save the list to:";
        l2.SetBounds(12, 272, 410, 18);

        pathBox.SetBounds(12, 292, 346, 24);
        pathBox.Text = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "FileList.txt");

        browseButton.Text = "Browse...";
        browseButton.SetBounds(366, 290, 82, 26);
        browseButton.Click += delegate { Browse(); };

        startButton.Text = "Make list";
        startButton.SetBounds(12, 338, 120, 30);
        startButton.Click += delegate { if (running) stop = true; else Start(); };

        status.Text = "Ready.";
        status.SetBounds(12, 382, 436, 18);

        Controls.AddRange(new Control[] {
            l1, selectAll, sources, addButton, removeButton, skipSystem, l2, pathBox, browseButton, startButton, status });
        AcceptButton = startButton;

        timer.Interval = 250;
        timer.Tick += delegate {
            status.Text = "Working... " + Interlocked.Read(ref fileCount).ToString("N0") + " files";
        };

        List<Source> folders = new List<Source>();
        List<bool> selected = new List<bool>();
        LoadSettings(folders, selected);
        LoadDrives();
        for (int i = 0; i < folders.Count; i++) sources.Items.Add(folders[i], selected[i]);
        UpdateButtons();
        FormClosing += delegate { SaveSettings(); };
    }

    // ---------- Settings ----------
    // Each line is a name, "=", and a value. For drives and folders, the value starts with + (selected) or -.

    static string SettingsFile
    {
        get
        {
            return Path.Combine(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileList"), "settings.txt");
        }
    }

    void LoadSettings(List<Source> folders, List<bool> selected)
    {
        try
        {
            if (!File.Exists(SettingsFile)) return;
            foreach (string line in File.ReadAllLines(SettingsFile))
            {
                int at = line.IndexOf('=');
                if (at < 0) continue;
                string name = line.Substring(0, at), value = line.Substring(at + 1);
                if (value.Length < 2) continue;
                bool on = value[0] == '+';
                if (name == "save") pathBox.Text = value;
                else if (name == "skip") skipSystem.Checked = value == "yes";
                else if (name == "drive") savedDrives[value.Substring(1)] = on;
                else if (name == "folder") { folders.Add(NewFolder(value.Substring(1))); selected.Add(on); }
            }
        }
        catch (Exception) { } // start with the normal choices
    }

    void SaveSettings()
    {
        List<string> lines = new List<string>();
        lines.Add("save=" + pathBox.Text);
        lines.Add("skip=" + (skipSystem.Checked ? "yes" : "no"));
        for (int i = 0; i < sources.Items.Count; i++)
        {
            Source s = (Source)sources.Items[i];
            bool on = sources.GetItemChecked(i);
            if (s.IsFolder) lines.Add("folder=" + (on ? "+" : "-") + s.Path);
            else savedDrives[s.Path] = on;
        }
        foreach (KeyValuePair<string, bool> d in savedDrives)
            lines.Add("drive=" + (d.Value ? "+" : "-") + d.Key);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile));
            File.WriteAllLines(SettingsFile, lines.ToArray());
        }
        catch (Exception) { } // the list is more important than the settings
    }

    static Source NewFolder(string path)
    {
        Source s = new Source();
        s.Path = path;
        s.Info = "(folder)";
        s.IsFolder = true;
        return s;
    }

    void UpdateButtons()
    {
        Source s = sources.SelectedItem as Source;
        removeButton.Enabled = !running && s != null && s.IsFolder;
        selectAll.Checked = sources.Items.Count > 0 && sources.CheckedItems.Count == sources.Items.Count;
    }

    // ---------- Window ----------

    void LoadDrives()
    {
        foreach (DriveInfo d in DriveInfo.GetDrives())
        {
            Source s = new Source();
            s.Path = d.Name;
            s.Info = d.DriveType.ToString();
            // Do not ask a network drive for its label: a disconnected one can freeze the window.
            if (d.DriveType == DriveType.Network) s.Info += "   " + NetworkPath(d.Name);
            else
            {
                try
                {
                    if (!d.IsReady) s.Info += "   (empty)";
                    else if (d.VolumeLabel != "") s.Info += "   " + d.VolumeLabel;
                }
                catch (Exception) { }
            }
            bool on;
            if (!savedDrives.TryGetValue(d.Name, out on)) on = d.DriveType == DriveType.Fixed;
            sources.Items.Add(s, on);
        }
    }

    void AddFolder()
    {
        using (FolderBrowserDialog dlg = new FolderBrowserDialog())
        {
            dlg.Description = "Select the folder to list.";
            dlg.ShowNewFolderButton = false;
            if (dlg.ShowDialog(this) == DialogResult.OK) AddFolder(dlg.SelectedPath);
        }
    }

    void AddFolder(string path)
    {
        // Clear the drive that holds this folder, because the user wants the folder only.
        for (int i = 0; i < sources.Items.Count; i++)
        {
            string other = ((Source)sources.Items[i]).Path;
            if (Same(other, path)) { sources.SetItemChecked(i, true); return; }
            if (IsInside(path, other)) sources.SetItemChecked(i, false);
        }
        sources.TopIndex = sources.Items.Add(NewFolder(path), true);
        UpdateButtons();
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
        List<Source> selected = new List<Source>();
        foreach (Source s in sources.CheckedItems)
        {
            // Do not list a folder two times if its drive is also selected.
            bool covered = false;
            foreach (Source other in sources.CheckedItems)
                if (IsInside(s.Path, other.Path)) covered = true;
            if (!covered) selected.Add(s);
        }
        if (selected.Count == 0) { Tell("Select one or more drives or folders."); return; }

        string path = pathBox.Text.Trim().Trim('"');
        bool skip = skipSystem.Checked;
        FileStream output;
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
            // The old text stays in the file until the new list is ready.
            output = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        }
        catch (Exception ex) { Tell("Cannot save to that location.\n\n" + ex.Message); return; }

        SaveSettings();
        fileCount = 0;
        stop = false;
        SetRunning(true);

        Thread worker = new Thread(delegate() {
            string message;
            try
            {
                using (output) message = MakeList(selected, skip, output);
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
        selectAll.Enabled = sources.Enabled = addButton.Enabled = skipSystem.Enabled =
            pathBox.Enabled = browseButton.Enabled = !on;
        UpdateButtons();
    }

    void Tell(string message) { MessageBox.Show(this, message, "FileList"); }

    // ---------- The list ----------

    string MakeList(List<Source> selected, bool skip, FileStream output)
    {
        List<Total> totals = new List<Total>();
        List<string> skipped = new List<string>();
        List<string> unread = new List<string>();
        long folderCount = 0;

        // The summary goes first but is known last, so the file part waits in a temporary file.
        // Windows deletes the temporary file automatically.
        using (FileStream temp = new FileStream(Path.GetTempFileName(), FileMode.Create,
            FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose))
        {
            StreamWriter body = new StreamWriter(temp, new UTF8Encoding(false));
            foreach (Source source in selected)
            {
                bool fixedDrive = IsFixedDrive(source.Path);
                List<Folder> todo = new List<Folder>(); // folders still to read, next one last
                Folder first = new Folder();
                first.Path = source.Path;
                todo.Add(first);

                while (todo.Count > 0 && !stop)
                {
                    Folder folder = todo[todo.Count - 1];
                    todo.RemoveAt(todo.Count - 1);
                    folderCount++;

                    if (folder.Level <= SummaryLevels)
                    {
                        Total t = new Total();
                        t.Path = folder.Path;
                        t.Level = folder.Level;
                        t.Parent = folder.Total;
                        if (t.Parent != null) t.Parent.Inside++;
                        folder.Total = t;
                        totals.Add(t);
                    }

                    List<string> lines = new List<string>();
                    List<string> inside = new List<string>();
                    bool complete = true;
                    int left = 0;
                    try
                    {
                        foreach (FileSystemInfo entry in Open(folder.Path).EnumerateFileSystemInfos())
                        {
                            if (stop) break;
                            string name = entry.Name;
                            if ((entry.Attributes & FileAttributes.Directory) == 0)
                            {
                                if (skip && IsJunkFile(name)) continue;
                                lines.Add(Describe(entry, folder.Total));
                                Interlocked.Increment(ref fileCount);
                                continue;
                            }
                            string full = Join(folder.Path, name);
                            if (skip && IsSystemFolder(folder.Path, name, fixedDrive))
                            {
                                skipped.Add(full);
                                left++;
                            }
                            else if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 && IsLink(full)) left++;
                            else inside.Add(full);
                        }
                    }
                    catch (Exception) { unread.Add(folder.Path); complete = false; }

                    if (lines.Count > 0)
                    {
                        lines.Sort(StringComparer.OrdinalIgnoreCase);
                        body.WriteLine();
                        body.WriteLine("[" + folder.Path + "]");
                        foreach (string line in lines) body.WriteLine(line);
                    }
                    else if (inside.Count == 0 && left == 0 && complete && !stop)
                    {
                        body.WriteLine();
                        body.WriteLine("[" + folder.Path + "]   (empty folder)");
                    }

                    inside.Sort(StringComparer.OrdinalIgnoreCase);
                    for (int i = inside.Count - 1; i >= 0; i--)
                    {
                        Folder f = new Folder();
                        f.Path = inside[i];
                        f.Level = folder.Level + 1;
                        f.Total = folder.Total;
                        todo.Add(f);
                    }
                }
            }
            body.Flush();

            output.SetLength(0);
            StreamWriter w = new StreamWriter(output, new UTF8Encoding(true));
            w.WriteLine(Title);
            if (stop) w.WriteLine("STOPPED BY USER. THIS LIST IS NOT COMPLETE.");
            w.WriteLine("Made: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "   Computer: " + Environment.MachineName);
            foreach (Source s in selected) w.WriteLine("Listed: " + s);
            w.WriteLine("Files: " + fileCount + "   Folders: " + folderCount);
            w.WriteLine("Windows and program files: " + (skip ? "skipped (see Part 3)" : "included"));
            w.WriteLine();
            w.WriteLine("Part 1 = summary of the top folders. Part 2 = all files. Part 3 = folders not listed.");
            w.WriteLine("Sizes are in bytes. Dates show the last change. A tab is between the columns.");

            w.WriteLine();
            w.WriteLine("=== PART 1: SUMMARY ===");
            w.WriteLine("Folder\tFiles\tSize\tNewest file");
            foreach (Total t in totals)
            {
                if (t.Level == SummaryLevels && t.Parent.Inside > SummaryLimit) continue;
                w.WriteLine(t.Path + "\t" + t.Files + "\t" + t.Bytes + "\t"
                    + (t.Files == 0 ? "-" : t.Newest.ToString("yyyy-MM-dd"))
                    + (t.Level == SummaryLevels - 1 && t.Inside > SummaryLimit
                        ? "\t(has " + t.Inside + " folders, see Part 2)" : ""));
            }

            w.WriteLine();
            w.WriteLine("=== PART 2: FILES ===");
            w.WriteLine("Name\tSize\tDate changed");
            w.Flush();
            temp.Position = 0;
            temp.CopyTo(output);

            w.WriteLine();
            w.WriteLine("=== PART 3: NOT LISTED ===");
            w.WriteLine("Windows and program folders skipped: " + skipped.Count);
            foreach (string s in skipped) w.WriteLine(s);
            w.WriteLine("Folders that could not be read: " + unread.Count);
            foreach (string s in unread) w.WriteLine(s);
            w.Flush();
        }

        string result = (stop ? "Stopped. The list is not complete." : "The list is complete.")
            + "\nFiles: " + fileCount.ToString("N0");
        if (unread.Count > 0)
            result += "\nFolders that could not be read: " + unread.Count.ToString("N0")
                + " (see the end of the list)";
        return result;
    }

    // One file line: name, size, date. Also adds the file to the totals.
    static string Describe(FileSystemInfo entry, Total total)
    {
        long size = 0;
        DateTime date = DateTime.MinValue;
        string line = entry.Name;
        try { size = ((FileInfo)entry).Length; line += "\t" + size; }
        catch (Exception) { line += "\t?"; }
        try { date = entry.LastWriteTime; line += "\t" + date.ToString("yyyy-MM-dd HH:mm"); }
        catch (Exception) { line += "\t?"; }
        for (Total t = total; t != null; t = t.Parent)
        {
            t.Files++;
            t.Bytes += size;
            if (date > t.Newest) t.Newest = date;
        }
        return line;
    }

    // ---------- What to skip ----------

    static readonly NameSet AnyDrive = new NameSet(
        "$Recycle.Bin", "System Volume Information", "RECYCLER", "$WinREAgent", "$SysReset",
        "$Windows.~BT", "$Windows.~WS", "$GetCurrent");

    static readonly NameSet LocalDrive = new NameSet(
        "Windows", "Windows.old", "Program Files", "Program Files (x86)", "ProgramData",
        "Recovery", "PerfLogs", "MSOCache", "Config.Msi");

    static readonly NameSet Junk = new NameSet("Thumbs.db", "desktop.ini", ".DS_Store");

    static bool IsSystemFolder(string parent, string name, bool fixedDrive)
    {
        // DfsrPrivate holds the private data that Windows Server uses to copy files between servers.
        if (Same(name, ".git") || Same(name, "node_modules") || Same(name, "DfsrPrivate")) return true;
        bool atDriveRoot = parent.Length == 3 && parent[1] == ':';
        // A network drive can have a normal folder with the name "Windows", so check local drives only.
        if (atDriveRoot) return AnyDrive.Has(name) || (fixedDrive && LocalDrive.Has(name));
        // C:\Users\<name>\AppData and C:\Users\<name>\.vscode (or similar) hold program settings, not documents.
        return fixedDrive && (Same(name, "AppData") || name.StartsWith(".")) && parent.Length > 9
            && Same(parent.Substring(1, 8), @":\Users\") && parent.IndexOf('\\', 9) < 0;
    }

    static bool IsJunkFile(string name) { return Junk.Has(name) || name.StartsWith("~$"); }

    static bool IsFixedDrive(string path)
    {
        try { return path[1] == ':' && new DriveInfo(path.Substring(0, 1)).DriveType == DriveType.Fixed; }
        catch (Exception) { return false; }
    }

    // ---------- Paths ----------

    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

    static string Join(string folder, string name)
    {
        return folder.EndsWith("\\") ? folder + name : folder + "\\" + name;
    }

    static bool IsInside(string path, string folder)
    {
        return !Same(path, folder) && path.StartsWith(Join(folder, ""), StringComparison.OrdinalIgnoreCase);
    }

    // The \\?\ prefix lets Windows read paths longer than 260 characters.
    static string LongPath(string path) { return path.StartsWith(@"\\") ? path : @"\\?\" + path; }

    static DirectoryInfo Open(string folder)
    {
        try { return new DirectoryInfo(LongPath(folder)); }
        catch (ArgumentException) { return new DirectoryInfo(folder); }
        catch (NotSupportedException) { return new DirectoryInfo(folder); }
    }

    // True for links to a different folder (junctions, symbolic links), which could loop forever.
    // False for OneDrive folders, which look almost the same but hold real files.
    static bool IsLink(string folder)
    {
        FindData data;
        IntPtr handle = FindFirstFile(LongPath(folder), out data);
        if (handle == new IntPtr(-1)) return true;
        FindClose(handle);
        return (data.ReparseTag & 0x20000000) != 0;
    }

    // W:\ -> \\SERVER\Share. Drive letters can be different on each PC, but this path is not.
    static string NetworkPath(string drive)
    {
        try
        {
            int size = 1024;
            StringBuilder name = new StringBuilder(size);
            return WNetGetConnection(drive.Substring(0, 2), name, ref size) == 0 ? name.ToString() : "";
        }
        catch (Exception) { return ""; }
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

    [DllImport("mpr.dll", CharSet = CharSet.Unicode, EntryPoint = "WNetGetConnectionW")]
    static extern int WNetGetConnection(string drive, StringBuilder name, ref int size);

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}

// A small list of names that ignores upper and lower case.
class NameSet
{
    Dictionary<string, bool> names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    public NameSet(params string[] items) { foreach (string s in items) names[s] = true; }
    public bool Has(string name) { return names.ContainsKey(name); }
}
