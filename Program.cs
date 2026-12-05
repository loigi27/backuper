using Microsoft.Win32;

namespace MatrixBackup;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(true, @"Local\MatrixBackup", out bool first);
        if (!first)
        {
            if (!args.Contains("--auto"))
                MessageBox.Show("O Matrix Backup já está aberto. Use o ícone perto do relógio.");
            return;
        }
        Application.Run(new Dashboard(args.Contains("--auto")));
    }
}

internal sealed class Dashboard : Form
{
    private static readonly Color Background = Color.FromArgb(4, 14, 11);
    private static readonly Color Surface = Color.FromArgb(10, 27, 20);
    private static readonly Color Green = Color.FromArgb(112, 255, 162);
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "MatrixBackup";
    private readonly Label storage = new() { AutoSize = true };
    private readonly Label location = new() { AutoSize = true };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly CheckBox startup = new() { Text = "Iniciar com o Windows", AutoSize = true };
    private readonly ListView files = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
        BackColor = Surface, ForeColor = Green, BorderStyle = BorderStyle.FixedSingle
    };
    private readonly Button run = Button("Copiar agora");
    private readonly NotifyIcon tray;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 5000 };
    private string? root, folder;
    private bool busy, automaticPending, exiting, loadingStartup, waitingForDrive, askingToCopy;

    public Dashboard(bool automatic)
    {
        automaticPending = automatic;
        Text = "Matrix Backup";
        BackColor = Background;
        ForeColor = Green;
        Font = new Font("Consolas", 11);
        ClientSize = new Size(920, 600);
        MinimumSize = new Size(880, 480);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 6
        };
        for (int i = 0; i < 4; i++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        Controls.Add(layout);
        layout.Controls.Add(new Label
        {
            Text = "M A T R I X   /   B A C K U P", Font = new Font("Consolas", 25, FontStyle.Bold),
            AutoSize = true, Margin = new Padding(0, 0, 0, 12)
        }, 0, 0);
        layout.Controls.Add(storage, 0, 1);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Padding = new Padding(0, 10, 0, 8) };
        var refresh = Button("Atualizar");
        var up = Button("Subir pasta");
        actions.Controls.AddRange(new Control[] { run, refresh, up, startup });
        layout.Controls.Add(actions, 0, 2);
        layout.Controls.Add(location, 0, 3);
        files.Columns.Add("Nome", 470);
        files.Columns.Add("Tipo", 115);
        files.Columns.Add("Tamanho", 140);
        layout.Controls.Add(files, 0, 4);
        layout.Controls.Add(status, 0, 5);

        var menu = new ContextMenuStrip();
        tray = new NotifyIcon { Icon = SystemIcons.Application, Visible = true, Text = Text, ContextMenuStrip = menu };
        menu.Items.Add("Abrir Matrix Backup", null, (_, _) => OpenDashboard());
        menu.Items.Add("Sair", null, (_, _) =>
        {
            if (busy || askingToCopy) { tray.ShowBalloonTip(2500, Text, "Conclua a operação em andamento.", ToolTipIcon.Info); return; }
            exiting = true;
            Close();
        });
        tray.DoubleClick += (_, _) => OpenDashboard();
        FormClosing += (_, e) =>
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        };
        FormClosed += (_, _) => { timer.Dispose(); tray.Dispose(); menu.Dispose(); };
        refresh.Click += (_, _) => RefreshDisk();
        up.Click += (_, _) =>
        {
            if (folder != null && folder != root)
            {
                folder = Path.GetDirectoryName(folder) ?? root;
                RefreshDisk();
            }
        };
        files.DoubleClick += (_, _) =>
        {
            if (files.SelectedItems.Count > 0 && files.SelectedItems[0].Tag is string path)
            {
                folder = path;
                RefreshDisk();
            }
        };
        run.Click += async (_, _) => await RunBackup();
        startup.CheckedChanged += (_, _) => SetStartup();
        timer.Tick += async (_, _) => await CheckAutomatic();
        Shown += async (_, _) =>
        {
            ReadStartup();
            if (automatic) { Hide(); timer.Start(); await CheckAutomatic(); }
            else RefreshDisk();
        };
        if (automatic) { WindowState = FormWindowState.Minimized; ShowInTaskbar = false; }
    }

    private static Button Button(string title) => new()
    {
        Text = title, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Surface,
        ForeColor = Green, Padding = new Padding(7, 3, 7, 3)
    };

    private void OpenDashboard()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        RefreshDisk();
    }

    private static string StartupCommand => $"\"{Environment.ProcessPath}\" --auto";

    private void ReadStartup()
    {
        loadingStartup = true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
            startup.Checked = string.Equals(key?.GetValue(StartupName) as string, StartupCommand,
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) { status.Text = error.Message; }
        finally { loadingStartup = false; }
    }

    private void SetStartup()
    {
        if (loadingStartup) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
            if (startup.Checked)
            {
                if (string.Equals(Path.GetFileName(Environment.ProcessPath), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Abra o MatrixBackup.exe publicado para ativar esta opção.");
                key.SetValue(StartupName, StartupCommand);
                status.Text = "O backup automático foi ativado para esta conta.";
            }
            else
            {
                key.DeleteValue(StartupName, false);
                status.Text = "O backup automático foi desativado.";
            }
        }
        catch (Exception error) { ReadStartup(); status.Text = error.Message; }
    }

    private async Task CheckAutomatic()
    {
        if (!automaticPending || busy || askingToCopy) return;
        long remaining = 600_000 - Environment.TickCount64;
        if (remaining > 0)
        {
            status.Text = $"Backup automático em cerca de {Math.Ceiling(remaining / 1000.0):0} s.";
            return;
        }
        try
        {
            if (Backup.FindDrive() == null)
            {
                waitingForDrive = true;
                status.Text = "Aguardando o HD Python.";
                return;
            }
            if (waitingForDrive)
            {
                askingToCopy = true;
                try
                {
                    OpenDashboard();
                    var answer = MessageBox.Show(this,
                        "O HD Python foi conectado. Quer fazer o backup agora?",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2);
                    if (answer != DialogResult.Yes)
                    {
                        automaticPending = false;
                        timer.Stop();
                        status.Text = "Backup adiado. Use Copiar agora quando quiser.";
                        return;
                    }
                }
                finally { askingToCopy = false; }
            }
            await RunBackup();
        }
        catch (Exception error) { status.Text = error.Message; }
    }

    private async Task RunBackup()
    {
        if (busy) return;
        busy = true;
        run.Enabled = false;
        status.Text = "Verificando Imagens e Documentos…";
        try
        {
            var result = await Task.Run(Backup.Run);
            automaticPending = false;
            timer.Stop();
            var summary = $"{result.Files} arquivo(s) copiado(s) · {result.Folders} pasta(s) criada(s) · {result.Errors} item(ns) com erro";
            status.Text = summary;
            if (result.Errors > 0 && Visible)
                MessageBox.Show(this, summary + "\n\n" + string.Join("\n", result.Details), Text);
            if (!Visible)
                tray.ShowBalloonTip(4000, Text, summary, result.Errors > 0 ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }
        catch (Exception error)
        {
            status.Text = error.Message;
        }
        finally
        {
            busy = false;
            run.Enabled = true;
            if (Visible) RefreshDisk();
        }
    }

    private void RefreshDisk()
    {
        files.BeginUpdate();
        try
        {
            files.Items.Clear();
            var drive = Backup.FindDrive();
            var newRoot = drive?.RootDirectory.FullName;
            if (root != newRoot || folder == null || !Directory.Exists(folder))
                folder = newRoot;
            root = newRoot;
            storage.Text = "●  HD PYTHON DESCONECTADO";
            location.Text = "";
            if (drive == null || folder == null) return;
            long total = drive.TotalSize;
            long free = drive.AvailableFreeSpace;
            storage.Text = $"●  PYTHON ({drive.Name.TrimEnd('\\')})   ·   {SizeText(total - free)} usados   /   {SizeText(total)} totais   ·   {SizeText(free)} livres";
            location.Text = folder;
            foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                var attrs = item.Attributes;
                bool directory = attrs.HasFlag(FileAttributes.Directory);
                bool link = attrs.HasFlag(FileAttributes.ReparsePoint);
                var row = new ListViewItem(new[] { item.Name, link ? "Link" : directory ? "Pasta" : "Arquivo",
                    item is FileInfo file && !link ? SizeText(file.Length) : "" });
                if (directory && !link) row.Tag = item.FullName;
                files.Items.Add(row);
            }
        }
        catch (Exception error) { status.Text = error.Message; }
        finally { files.EndUpdate(); }
    }

    private static string SizeText(long bytes)
    {
        var value = (double)bytes;
        string[] units = { "B", "KiB", "MiB", "GiB", "TiB" };
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:0.##} {units[unit]}";
    }
}
