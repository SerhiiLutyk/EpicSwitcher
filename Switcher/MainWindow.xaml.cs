using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using MessageBox = System.Windows.MessageBox;

namespace Switcher;

public partial class MainWindow : Window
{
    private readonly string _dataDirectory;
    private readonly string _configFilePath;
    private readonly string _profilesDirectory;

    private AppConfig _config = new();
    private ObservableCollection<AccountProfile> _profiles = new();

    private static readonly string EpicOnlineServicesPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicOnlineServices");

    private Storyboard? _statusPulseStoryboard;

    private static readonly string LastErrorLogPath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last_error.txt");

    public MainWindow()
    {
        InitializeComponent();

        var baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        _dataDirectory = Path.Combine(baseDir, "EpicAccountSwitcher");
        _configFilePath = Path.Combine(_dataDirectory, "config.json");

        // Dedicated folder for account backups — never use AppData root or live launcher paths
        _profilesDirectory = Path.Combine(baseDir, "Profiles");

        Directory.CreateDirectory(_dataDirectory);
        Directory.CreateDirectory(_profilesDirectory);

        LoadConfig();
        _config.EpicConfigPath = NormalizeEpicPath(_config.EpicConfigPath);

        if (string.IsNullOrWhiteSpace(_config.EpicConfigPath) || !Directory.Exists(_config.EpicConfigPath))
        {
            var autoPath = GetEpicConfigPath();
            if (!string.IsNullOrWhiteSpace(autoPath))
            {
                _config.EpicConfigPath = autoPath;
                SaveConfig();
            }
        }

        txtEpicFolder.Text = _config.EpicConfigPath ?? string.Empty;

        LoadProfiles();
        lstAccounts.ItemsSource = _profiles;
        UpdateActionsState();

        if (!IsRunningAsAdministrator())
            borderAdminWarning.Visibility = Visibility.Visible;
    }

    private static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    /// <summary>If path is .../EpicGamesLauncher (or does not end with Saved), point to .../EpicGamesLauncher/Saved.</summary>
    private static string NormalizeEpicPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path ?? string.Empty;
        var normalized = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var lastSegment = Path.GetFileName(normalized);
        if (!string.Equals(lastSegment, "Saved", StringComparison.OrdinalIgnoreCase))
            return Path.Combine(normalized, "Saved");
        return path;
    }

    /// <summary>Ensures destination parent exists before Move/Copy. Call before every Move or Copy.</summary>
    private static void EnsureDestinationParentExists(string? destinationPath)
    {
        if (string.IsNullOrWhiteSpace(destinationPath)) return;
        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
    }

    private static string GetEpicConfigPath()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EpicGamesLauncher",
            "Saved");
        return Directory.Exists(path) ? path : string.Empty;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnOpenEpic_Click(object sender, RoutedEventArgs e)
    {
        // Використовуємо вже наявну логіку запуску лаунчера
        RestartEpicLauncher();
    }

    private void BtnCloseEpic_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            KillEpicProcesses();
            TraceStep("USER ACTION: Close Epic pressed – all Epic processes requested to terminate.");
            MessageBox.Show(this,
                "Epic Games Launcher та пов'язані процеси було примусово закрито.",
                "Close Epic",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Не вдалося коректно закрити Epic-процеси:\n" + ex.Message,
                "Close Epic",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void BtnViewLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(LastErrorLogPath))
            {
                MessageBox.Show(this,
                    "Лог-файл поки порожній або ще не створений.",
                    "View Logs",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var psi = new ProcessStartInfo
            {
                FileName = LastErrorLogPath,
                UseShellExecute = true
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Не вдалося відкрити лог-файл:\n" + ex.Message,
                "View Logs",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void BtnBrowseEpicFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Select Epic Games config folder (Saved).",
            SelectedPath = _config.EpicConfigPath ?? string.Empty
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _config.EpicConfigPath = NormalizeEpicPath(dialog.SelectedPath);
            SaveConfig();
            txtEpicFolder.Text = _config.EpicConfigPath;
        }
    }

    private void LstAccounts_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (lstAccounts.SelectedItem is AccountProfile account)
        {
            txtAccountName.Text = account.Name;
            lblActiveAccount.Text = "Active account: " + account.Name;
        }
        else
        {
            lblActiveAccount.Text = "Active account: none";
        }
        UpdateActionsState();
    }

    private async void BtnSaveCurrentAsAccount_Click(object sender, RoutedEventArgs e)
    {
        try
        {
        if (!EnsureEpicPathSet()) return;

        var name = txtAccountName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Enter an account name.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            if (name.Contains(ch))
            {
                MessageBox.Show(this, "Account name contains invalid characters.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        AccountProfile? existing = null;
        foreach (var p in _profiles)
        {
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) { existing = p; break; }
        }
        if (existing != null)
        {
            var overwrite = MessageBox.Show(this,
                $"Account \"{name}\" already exists. Overwrite with current Epic state?",
                "Overwrite?", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (overwrite == MessageBoxResult.No) return;
        }

        _config.EpicConfigPath = NormalizeEpicPath(_config.EpicConfigPath);
        SaveConfig();
        var savedPath = _config.EpicConfigPath!;
        if (!IsEpicSessionPresent(savedPath))
        {
            MessageBox.Show(this, "Current Epic session appears empty or invalid. Log in and try again.", "Nothing to save", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetStatus("Saving...");
        StartStatusPulse();
        string tempProfilePath = "";
        string tempWebcachePath = "";
        try
        {
            var profilePathFinal = GetCanonicalProfilePath(name);
            TraceStep($"SAVE START: name='{name}', savedPath='{savedPath}', profilePathFinal='{profilePathFinal}'.");
            tempProfilePath = Path.Combine(_profilesDirectory, ".tmp_" + name + "_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            tempWebcachePath = Path.Combine(_profilesDirectory, ".tmp_" + name + "_Webcache_" + Guid.NewGuid().ToString("N").Substring(0, 8));

            await Task.Run(() =>
            {
                SetStatusFromBackground("Killing processes...");
                EnsureEpicProcessesTerminatedStrict();

                if (!Directory.Exists(savedPath))
                    throw new DirectoryNotFoundException("Saved folder not found.");

                EnsureParentDirectoryExists(tempProfilePath);
                Directory.CreateDirectory(tempProfilePath);

                // Copy only — never Move. Copy to temp first; commit only on full success.
                SetStatusFromBackground("Copying files...");
                CopyDirectory(savedPath, tempProfilePath, overwrite: true, onLockedFile: LogLockedFileToStatus, retryDelayMs: 500);

                var eosSource = EpicOnlineServicesPath;
                var eosDest = Path.Combine(tempProfilePath, "EpicOnlineServices");
                EnsureParentDirectoryExists(eosDest);
                if (Directory.Exists(eosSource))
                    CopyDirectory(eosSource, eosDest, overwrite: true, onLockedFile: LogLockedFileToStatus, retryDelayMs: 500);

                var savedFolderParent = Path.GetDirectoryName(_config.EpicConfigPath);
                if (!string.IsNullOrWhiteSpace(savedFolderParent))
                {
                    var webcacheSource = Path.Combine(savedFolderParent, "Webcache");
                    if (Directory.Exists(webcacheSource))
                    {
                        EnsureParentDirectoryExists(tempWebcachePath);
                        if (Directory.Exists(tempWebcachePath)) Directory.Delete(tempWebcachePath, recursive: true);
                        CopyDirectory(webcacheSource, tempWebcachePath, overwrite: true, onLockedFile: LogLockedFileToStatus, retryDelayMs: 500);
                    }
                }

                // Commit: atomic rename-old → move-new → delete-old (no direct delete of live backup).
                string? profileOld = null;
                string? webcacheFinal = null;
                string? webcacheOld = null;

                if (existing != null && Directory.Exists(profilePathFinal))
                {
                    profileOld = profilePathFinal + "_OLD";
                    if (Directory.Exists(profileOld))
                    {
                        try { Directory.Delete(profileOld, recursive: true); } catch { }
                    }
                    Directory.Move(profilePathFinal, profileOld);
                }

                webcacheFinal = Path.Combine(_profilesDirectory, name + "_Webcache");
                if (existing != null && Directory.Exists(webcacheFinal))
                {
                    webcacheOld = webcacheFinal + "_OLD";
                    if (Directory.Exists(webcacheOld))
                    {
                        try { Directory.Delete(webcacheOld, recursive: true); } catch { }
                    }
                    Directory.Move(webcacheFinal, webcacheOld);
                }

                try
                {
                    Directory.Move(tempProfilePath, profilePathFinal);

                    if (Directory.Exists(tempWebcachePath))
                    {
                        if (webcacheFinal == null)
                            webcacheFinal = Path.Combine(_profilesDirectory, name + "_Webcache");
                        Directory.Move(tempWebcachePath, webcacheFinal);
                    }

                    // Validation: новий профіль має бути валідним, інакше відкат.
                    if (!IsProfileValid(profilePathFinal))
                    {
                        TraceStep($"SAVE VALIDATION FAILED for '{profilePathFinal}'. Rolling back to OLD.");
                        throw new InvalidOperationException("Saved profile is invalid after commit.");
                    }

                    // New data is in place and valid: old backups can be safely removed.
                    if (profileOld != null && Directory.Exists(profileOld))
                    {
                        try { Directory.Delete(profileOld, recursive: true); } catch { }
                    }
                    if (webcacheOld != null && Directory.Exists(webcacheOld))
                    {
                        try { Directory.Delete(webcacheOld, recursive: true); } catch { }
                    }
                }
                catch
                {
                    // Rollback: restore OLD if new move or validation failed.
                    if (Directory.Exists(profileOld ?? string.Empty) && !Directory.Exists(profilePathFinal))
                    {
                        try { Directory.Move(profileOld!, profilePathFinal); } catch { }
                    }
                    if (webcacheFinal != null && webcacheOld != null &&
                        Directory.Exists(webcacheOld) && !Directory.Exists(webcacheFinal))
                    {
                        try { Directory.Move(webcacheOld, webcacheFinal); } catch { }
                    }
                    throw;
                }
            });

            // Після виходу з Task.Run профіль гарантовано валідний (IsProfileValid пройшов)
            if (!IsProfileValid(profilePathFinal))
            {
                // Додатковий запобіжник: якщо щось пішло не так поза Task.Run
                TraceStep($"POST-SAVE VALIDATION FAILED for '{profilePathFinal}'. Deleting broken profile.");
                try { Directory.Delete(profilePathFinal, recursive: true); } catch { }
                MessageBox.Show(this, "Збереження не вдалося: дані профілю неповні або пошкоджені.", "Save failed", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            TraceStep($"SAVE SUCCESS: profile '{name}' stored at '{profilePathFinal}'.");

            if (existing != null)
                existing.ProfilePath = profilePathFinal;
            else
                _profiles.Add(new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = name, ProfilePath = profilePathFinal });

            SaveProfiles();
            txtAccountName.Clear();
            StopStatusPulse();
            SetStatus("Saved.");
            MessageBox.Show(this, "Current Epic state saved as account.", "Done", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (InvalidOperationException)
        {
            StopStatusPulse();
            SetStatus("Ready");
            CleanupTempProfileFolders(tempProfilePath, tempWebcachePath);
            MessageBox.Show(this, "Close Epic Games Launcher and try again.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (IOException ioEx) when (ioEx.Message.Contains("being used") || ioEx.Message.Contains("used by another"))
        {
            StopStatusPulse();
            SetStatus("Ready");
            CleanupTempProfileFolders(tempProfilePath, tempWebcachePath);
            MessageBox.Show(this, "Folder in use. Close Epic Games Launcher.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (DirectoryNotFoundException dnEx)
        {
            StopStatusPulse();
            SetStatus("Ready");
            CleanupTempProfileFolders(tempProfilePath, tempWebcachePath);
            System.Diagnostics.Debug.WriteLine(dnEx.ToString());
            var pathHint = !string.IsNullOrWhiteSpace(dnEx.Message) ? $"\n\nDetails: {dnEx.Message}" : "";
            MessageBox.Show(this, "A required folder could not be found. Please check that the Epic config path points to the Saved folder and try again." + pathHint, "Path not found", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex) when (ex is IOException && (ex.Message.Contains("Could not find a part of the path", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("part of the path", StringComparison.OrdinalIgnoreCase)))
        {
            StopStatusPulse();
            SetStatus("Ready");
            CleanupTempProfileFolders(tempProfilePath, tempWebcachePath);
            System.Diagnostics.Debug.WriteLine(ex.ToString());
            MessageBox.Show(this, "A folder or file in the path could not be found. Please check the Epic config folder (Saved) and try again.\n\nDetails: " + ex.Message, "Path not found", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            StopStatusPulse();
            SetStatus("Ready");
            CleanupTempProfileFolders(tempProfilePath, tempWebcachePath);
            System.Diagnostics.Debug.WriteLine(ex.ToString());
            MessageBox.Show(this, "Failed to save account:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        }
        catch (Exception ex)
        {
            try { StopStatusPulse(); } catch { }
            try { SetStatus("Ready"); } catch { }
            System.Diagnostics.Debug.WriteLine(ex.ToString());
            MessageBox.Show(this, "Помилка:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnSwitchAccount_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureEpicPathSet()) return;
        if (_profiles.Count == 0)
        {
            MessageBox.Show(this, "No saved accounts.", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (lstAccounts.SelectedItem is not AccountProfile selected)
        {
            MessageBox.Show(this, "Select an account from the list.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _config.EpicConfigPath = NormalizeEpicPath(_config.EpicConfigPath);
        SaveConfig();

        var profilePathToUse = selected.ProfilePath;
        if (!Directory.Exists(profilePathToUse))
            profilePathToUse = GetCanonicalProfilePath(selected.Name);
        if (!Directory.Exists(profilePathToUse))
        {
            MessageBox.Show(this, "Backup folder for this account is missing (deleted or not created). Remove the account from the list or save current state as this account again.", "Profile not found", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            var entryCount = Directory.GetFileSystemEntries(profilePathToUse).Length;
            if (entryCount == 0)
            {
                MessageBox.Show(this, "Помилка: Профіль порожній. Перезбережіть його.", "Порожній профіль", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        catch
        {
            MessageBox.Show(this, "Не вдалося прочитати папку профілю. Перезбережіть акаунт.", "Помилка профілю", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetStatus("Перемикання акаунта...");
        StartStatusPulse();
        try
        {
            SetStatus("Вбиваємо процеси...");
            KillEpicProcesses();
            SetStatus("Очікування звільнення файлів системою...");
            await Task.Delay(3000);
            bool switchHadSkips = false;
            bool switchHadCriticalSkips = false;
            await Task.Run(() =>
            {
                EnsureParentDirectoryExists(_config.EpicConfigPath);
                EnsureParentDirectoryExists(EpicOnlineServicesPath);

                var targetProfilePath = Directory.Exists(selected.ProfilePath) ? selected.ProfilePath : GetCanonicalProfilePath(selected.Name);
                if (!Directory.Exists(targetProfilePath))
                    throw new DirectoryNotFoundException("Backup folder for this account is missing from disk.");

                EnsureEpicProcessesTerminatedStrict();

                var savedPath = _config.EpicConfigPath!;

                try
                {
                    var r = RunSwitchAccountOperations(savedPath, targetProfilePath, selected, SetStatusFromBackground);
                    switchHadSkips = r.hadSkips;
                    switchHadCriticalSkips = r.hadCriticalSkips;
                }
                catch (DirectoryNotFoundException)
                {
                    EnsureParentDirectoryExists(savedPath);
                    EnsureParentDirectoryExists(Path.GetDirectoryName(EpicOnlineServicesPath));
                    var r = RunSwitchAccountOperations(savedPath, targetProfilePath, selected, SetStatusFromBackground);
                    switchHadSkips = r.hadSkips;
                    switchHadCriticalSkips = r.hadCriticalSkips;
                }
                catch (IOException ex) when (ex.Message.Contains("Could not find a part of the path", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("part of the path", StringComparison.OrdinalIgnoreCase))
                {
                    EnsureParentDirectoryExists(savedPath);
                    EnsureParentDirectoryExists(Path.GetDirectoryName(EpicOnlineServicesPath));
                    var r = RunSwitchAccountOperations(savedPath, targetProfilePath, selected, SetStatusFromBackground);
                    switchHadSkips = r.hadSkips;
                    switchHadCriticalSkips = r.hadCriticalSkips;
                }
            });

            StopStatusPulse();
            SetStatus(switchHadCriticalSkips
                ? "Увага: частину даних сесії не скопійовано. Можливо, знадобиться повторний логін."
                : (switchHadSkips ? "Акаунт змінено (деякі лог-файли пропущено)" : "Готово!"));
            _config.LastActiveAccountName = selected.Name;
            SaveConfig();
            RestartEpicLauncher();
        }
        catch (UnauthorizedAccessException uaEx)
        {
            StopStatusPulse();
            SetStatus("Готово");
            MessageBox.Show(this, "File access denied. Make sure Epic Games Launcher is fully closed and try again.\n\n" + uaEx.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (IOException ioEx) when (ioEx.Message.Contains("being used") || ioEx.Message.Contains("used by another") || ioEx.Message.Contains("access") || ioEx.Message.Contains("denied"))
        {
            StopStatusPulse();
            SetStatus("Folder in use or access denied. Close Epic Launcher.");
            MessageBox.Show(this, "Folder in use or access denied. Close Epic Games Launcher and try again.\n\n" + ioEx.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (DirectoryNotFoundException dnEx)
        {
            StopStatusPulse();
            SetStatus("Ready");
            System.Diagnostics.Debug.WriteLine(dnEx.ToString());
            var pathHint = !string.IsNullOrWhiteSpace(dnEx.Message) ? $"\n\nDetails: {dnEx.Message}" : "";
            MessageBox.Show(this, "A required folder could not be found. Please check that the Epic config path and profile folder exist." + pathHint, "Path not found", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex) when (ex is IOException && (ex.Message.Contains("Could not find a part of the path", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("part of the path", StringComparison.OrdinalIgnoreCase)))
        {
            StopStatusPulse();
            SetStatus("Ready");
            System.Diagnostics.Debug.WriteLine(ex.ToString());
            MessageBox.Show(this, "A folder or file in the path could not be found. Please check the Epic config folder (Saved) and profile.\n\nDetails: " + ex.Message, "Path not found", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            StopStatusPulse();
            SetStatus("Switch failed.");
            System.Diagnostics.Debug.WriteLine(ex.ToString());
            MessageBox.Show(this, "Failed to switch account:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnRenameAccount_Click(object sender, RoutedEventArgs e)
    {
        if (lstAccounts.SelectedItem is not AccountProfile selected)
        {
            MessageBox.Show(this, "Select an account to rename.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var newName = txtAccountName.Text.Trim();
        if (string.IsNullOrWhiteSpace(newName))
        {
            MessageBox.Show(this, "Enter a new account name.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            if (newName.Contains(ch))
            {
                MessageBox.Show(this, "Invalid characters in name.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        foreach (var p in _profiles)
        {
            if (!string.Equals(p.Id, selected.Id, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.Name, newName, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "An account with that name already exists.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        try
        {
            var oldPath = selected.ProfilePath;
            var newPath = Path.Combine(_profilesDirectory, newName);
            if (Directory.Exists(oldPath))
            {
                if (Directory.Exists(newPath)) throw new IOException($"Folder \"{newName}\" already exists.");
                Directory.Move(oldPath, newPath);
                selected.ProfilePath = newPath;
            }
            selected.Name = newName;
            SaveProfiles();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Failed to rename:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnDeleteAccount_Click(object sender, RoutedEventArgs e)
    {
        if (lstAccounts.SelectedItem is not AccountProfile selected)
        {
            MessageBox.Show(this, "Select an account to delete.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var confirm = MessageBox.Show(this,
            $"Delete account \"{selected.Name}\"? Its local backup will be removed.",
            "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm == MessageBoxResult.No) return;

        var profileName = selected.Name;
        SetStatus("Deleting...");
        StartStatusPulse();
        try
        {
            await Task.Run(() => DeleteAccountBackupOnly(profileName));
            _profiles.Remove(selected);
            SaveProfiles();
            StopStatusPulse();
            SetStatus("Deleted.");
        }
        catch
        {
            StopStatusPulse();
            SetStatus("Ready");
        }
        txtAccountName.Clear();
        UpdateActionsState();
    }

    /// <summary>Deletes ONLY this account's subfolder under .\Profiles\{accountName}\ and .\Profiles\{accountName}_Webcache. No cross-contamination.</summary>
    private void DeleteAccountBackupOnly(string accountName)
    {
        var accountsRoot = Path.GetFullPath(_profilesDirectory);
        if (string.IsNullOrWhiteSpace(accountName) || accountName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return;

        var profileDir = Path.Combine(_profilesDirectory, accountName);
        var webcacheDir = Path.Combine(_profilesDirectory, accountName + "_Webcache");

        foreach (var path in new[] { profileDir, webcacheDir })
        {
            if (!Directory.Exists(path)) continue;
            var fullPath = Path.GetFullPath(path);
            if (!fullPath.StartsWith(accountsRoot, StringComparison.OrdinalIgnoreCase))
                continue;
            var relative = fullPath.Length > accountsRoot.Length
                ? fullPath.Substring(accountsRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                : "";
            var expectedName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(relative) || relative != expectedName)
                continue;
            try { Directory.Delete(path, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private async void BtnLogout_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureEpicPathSet()) return;
        var confirm = MessageBox.Show(this,
            "Log out from current Epic account? Local session data will be removed.",
            "Logout", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm == MessageBoxResult.No) return;

        SetStatus("Logging out...");
        StartStatusPulse();
        await Task.Delay(500); // small delay before strict kill
        try
        {
            await Task.Run(() =>
            {
                var savedPath = _config.EpicConfigPath!;

                // Step A: force save current account to LastActiveAccountName profile.
                if (string.IsNullOrWhiteSpace(_config.LastActiveAccountName))
                    throw new InvalidOperationException("No active account tracked. Switch to an account and save it before logging out.");

                EnsureEpicProcessesTerminatedStrict();

                if (!IsProfileValid(savedPath))
                    throw new InvalidOperationException("Current Epic session appears empty or invalid. Logout aborted to protect backups.");

                var profilePath = GetCanonicalProfilePath(_config.LastActiveAccountName);
                Directory.CreateDirectory(profilePath);
                CopyDirectory(savedPath, profilePath, overwrite: true, null, null, null, 500);

                // Step B: verify files actually copied.
                var iniInProfile = Path.Combine(profilePath, "Config", "Windows", "GameUserSettings.ini");
                if (!File.Exists(iniInProfile))
                    throw new InvalidOperationException("Failed to back up current session (no GameUserSettings.ini in backup). Close Epic Games Launcher and try again.");

                var savedParentDir = Path.GetDirectoryName(savedPath);
                if (!string.IsNullOrWhiteSpace(savedParentDir))
                {
                    var webcacheSource = Path.Combine(savedParentDir, "Webcache");
                    var webcacheDest = Path.Combine(_profilesDirectory, _config.LastActiveAccountName + "_Webcache");
                    if (Directory.Exists(webcacheSource))
                    {
                        Directory.CreateDirectory(webcacheDest);
                        CopyDirectory(webcacheSource, webcacheDest, overwrite: true, null, null, null, 500);
                    }
                }

                // Step C: only after successful backup, clear AppData Saved.
                if (Directory.Exists(savedPath))
                {
                    Directory.Delete(savedPath, recursive: true);
                    Directory.CreateDirectory(savedPath);
                }
            });
            StopStatusPulse();
            SetStatus("Logged out.");
            _config.LastActiveAccountName = string.Empty;
            SaveConfig();
            RestartEpicLauncher();
        }
        catch (Exception ex)
        {
            StopStatusPulse();
            SetStatus("Logout failed.");
            MessageBox.Show(this, "Logout failed:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool WaitForEpicToClose(int maxWaitSeconds = 10)
    {
        KillEpicProcesses();
        System.Threading.Thread.Sleep(1000); // Allow Windows to release file handles
        for (int i = 0; i < maxWaitSeconds * 2; i++)
        {
            var launcher = Process.GetProcessesByName("EpicGamesLauncher");
            var webHelper = Process.GetProcessesByName("EpicWebHelper");
            var crashReport = Process.GetProcessesByName("CrashReportClient");
            if (launcher.Length == 0 && webHelper.Length == 0 && crashReport.Length == 0)
            {
                System.Threading.Thread.Sleep(500);
                return true;
            }
            System.Threading.Thread.Sleep(500);
        }
        return false;
    }

    /// <summary>Nuclear kill: any process whose name contains Epic, EOS, or Origin. Skips current process. Caller should await Task.Delay(3000) after.</summary>
    private static void KillEpicProcesses()
    {
        try
        {
            var currentId = Process.GetCurrentProcess().Id;
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    if (process.Id == currentId) continue; // НЕ ВБИВАТИ СЕБЕ

                    var name = process.ProcessName;
                    if (name.Contains("Epic", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("EOS", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Origin", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "EpicWebHelper", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "EpicGamesLauncherService", StringComparison.OrdinalIgnoreCase))
                    {
                        process.Kill();
                        process.WaitForExit(2000);
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private void RestartEpicLauncher()
    {
        try
        {
            KillEpicProcesses();
            System.Threading.Thread.Sleep(1500);
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(_config.EpicLauncherPath))
                candidates.Add(_config.EpicLauncherPath);
            candidates.Add(@"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe");
            candidates.Add(@"C:\Program Files\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe");

            string? foundPath = null;
            foreach (var path in candidates)
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) { foundPath = path; break; }
            }
            if (foundPath == null)
            {
                MessageBox.Show(this, "EpicGamesLauncher.exe not found. Start the launcher manually.", "Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _config.EpicLauncherPath = foundPath;
            SaveConfig();
            Process.Start(new ProcessStartInfo { FileName = foundPath, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not start launcher:\n" + ex.Message + "\nStart it manually.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadConfig()
    {
        try
        {
            if (File.Exists(_configFilePath))
            {
                var json = File.ReadAllText(_configFilePath);
                _config = JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
            }
        }
        catch { _config = new AppConfig(); }
    }

    private void SaveConfig()
    {
        var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_configFilePath, json);
    }

    /// <summary>Strict process termination: EpicGamesLauncher, EpicWebHelper, EpicOnlineServicesHost must all be killed or we abort.</summary>
    private static void EnsureEpicProcessesTerminatedStrict(int maxWaitSeconds = 10)
    {
        string[] names = { "EpicGamesLauncher", "EpicWebHelper", "EpicOnlineServicesHost" };
        var deadline = DateTime.UtcNow.AddSeconds(maxWaitSeconds);

        foreach (var n in names)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(n))
                {
                    try { p.Kill(); } catch { }
                }
            }
            catch { }
        }

        while (DateTime.UtcNow < deadline)
        {
            bool anyLeft = false;
            foreach (var n in names)
            {
                try
                {
                    if (Process.GetProcessesByName(n).Length > 0)
                    {
                        anyLeft = true;
                        break;
                    }
                }
                catch { }
            }
            if (!anyLeft) return;
            System.Threading.Thread.Sleep(500);
        }

        throw new InvalidOperationException("Epic processes are still running. Close Epic Games Launcher and try again.");
    }

    private static void TryLogSkippedFile(string path, string reason)
    {
        try
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {reason} | {path}{Environment.NewLine}";
            File.AppendAllText(LastErrorLogPath, line);
        }
        catch
        {
            // Logging must never crash the app.
        }
    }

    private static void TraceStep(string message)
    {
        try
        {
            var line = $"{DateTime.Now:HH:mm:ss} | [TRACE] | {message}{Environment.NewLine}";
            File.AppendAllText(LastErrorLogPath, line);
        }
        catch
        {
            // Tracing must never crash the app.
        }
    }

    /// <summary>Canonical path for an account's backup folder. Ensures path independence: .\Profiles\{accountName}\</summary>
    private string GetCanonicalProfilePath(string accountName)
    {
        if (string.IsNullOrWhiteSpace(accountName) || accountName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return Path.Combine(_profilesDirectory, accountName?.Trim() ?? "");
        return Path.Combine(_profilesDirectory, accountName.Trim());
    }

    private void LoadProfiles()
    {
        var accountsFile = Path.Combine(_dataDirectory, "accounts.json");
        _profiles.Clear();
        if (!File.Exists(accountsFile)) return;
        try
        {
            var json = File.ReadAllText(accountsFile);
            var list = JsonSerializer.Deserialize<List<AccountProfile>>(json);
            if (list == null) return;
            foreach (var p in list)
            {
                if (string.IsNullOrWhiteSpace(p.Name)) continue;
                p.ProfilePath = GetCanonicalProfilePath(p.Name);
                _profiles.Add(p);
            }
        }
        catch { }
    }

    private void SaveProfiles()
    {
        var accountsFile = Path.Combine(_dataDirectory, "accounts.json");
        foreach (var p in _profiles)
            p.ProfilePath = GetCanonicalProfilePath(p.Name);
        var json = JsonSerializer.Serialize(_profiles, new JsonSerializerOptions { WriteIndented = true });
        var tempFile = accountsFile + ".tmp";
        File.WriteAllText(tempFile, json);
        File.Move(tempFile, accountsFile, overwrite: true);
    }

    private bool EnsureEpicPathSet()
    {
        _config.EpicConfigPath = NormalizeEpicPath(_config.EpicConfigPath);
        SaveConfig();
        if (!string.IsNullOrWhiteSpace(_config.EpicConfigPath) && Directory.Exists(_config.EpicConfigPath))
            return true;
        MessageBox.Show(this, "Set the Epic config folder first (Browse).", "Config needed", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    /// <summary>Updates status bar from any thread (marshals to UI).</summary>
    private void SetStatusFromBackground(string message)
    {
        Dispatcher.InvokeAsync(() => SetStatus(message));
    }

    /// <summary>Ensures the parent directory of the given path exists (creates full chain).</summary>
    private static void EnsureParentDirectoryExists(string? path)
    {
        EnsureDestinationParentExists(path);
    }

    /// <summary>On save failure, remove temp folders so we never leave corrupted/empty .\Profiles\ subfolders.</summary>
    private static void CleanupTempProfileFolders(string tempProfilePath, string tempWebcachePath)
    {
        foreach (var path in new[] { tempProfilePath, tempWebcachePath })
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) continue;

            try
            {
                var full = Path.GetFullPath(path);
                var baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var profilesRoot = Path.GetFullPath(Path.Combine(baseDir, "Profiles"));

                // Видаляємо тільки тимчасові папки всередині .\Profiles, які починаються з ".tmp_".
                if (full.StartsWith(profilesRoot, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(full).StartsWith(".tmp_", StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch
            {
                // Silent cleanup failure is acceptable here.
            }
        }
    }

    /// <summary>Ensures dest path is completely empty. Delete; if locked, move to temp. Residual files cause session conflicts.</summary>
    private static void EnsureSavedFolderRemoved(string destPath)
    {
        if (!Directory.Exists(destPath)) return;
        try
        {
            Directory.Delete(destPath, recursive: true);
            return;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        try
        {
            var tempPath = Path.Combine(Path.GetTempPath(), "EpicSwitcher_old_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.Move(destPath, tempPath);
        }
        catch { /* best effort */ }
    }

    /// <summary>Try Move; on failure (locked) fall back to Copy + Delete. Saved folder swap must succeed or fallback.</summary>
    private static void TryMoveOrCopyDelete(string sourceDir, string destDir, bool overwrite, Action<string>? setStatus, Action? onAnySkip, out bool hadSkips)
    {
        hadSkips = false;
        EnsureDestinationParentExists(destDir);
        try
        {
            if (Directory.Exists(destDir)) Directory.Delete(destDir, recursive: true);
            Directory.Move(sourceDir, destDir);
            return;
        }
        catch (IOException)
        {
            System.Diagnostics.Debug.WriteLine($"[TryMoveOrCopyDelete] Move failed, fallback Copy+Delete: {sourceDir} -> {destDir}");
        }
        catch (UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"[TryMoveOrCopyDelete] Move access denied, fallback Copy+Delete: {sourceDir} -> {destDir}");
        }
        bool skipped = false;
        try
        {
            setStatus?.Invoke("Копіюємо дані...");
            CopyDirectory(sourceDir, destDir, overwrite, null, () => skipped = true, retryDelayMs: 500);
            hadSkips = skipped;
            try { Directory.Delete(sourceDir, recursive: true); } catch { /* leave source if locked */ }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TryMoveOrCopyDelete] Copy fallback failed: {ex}");
            throw;
        }
    }

    private (bool hadSkips, bool hadCriticalSkips) RunSwitchAccountOperations(string savedPath, string targetProfilePath, AccountProfile selected, Action<string>? setStatus)
    {
        bool hadSkips = false;
        bool hadCriticalSkips = false;

        // Гарантовано вбиваємо всі Epic-процеси перед будь-якими файловими операціями.
        EnsureEpicProcessesTerminatedStrict();
        // Додаткова пауза, щоб Windows зняла всі файлові блокування.
        System.Threading.Thread.Sleep(1500);

        TraceStep($"START SWITCH: to '{selected.Name}'. savedPath={savedPath}, targetProfilePath={targetProfilePath}");

        // Step 1: identify current account ONLY via LastActiveAccountName (no guessing).
        var currentProfileName = !string.IsNullOrWhiteSpace(_config.LastActiveAccountName)
            ? _config.LastActiveAccountName
            : null;

    // Step 2: auto-save live AppData into .\Profiles\{LastActiveAccountName} using overwrite-only, no deletes.
    // Only if Saved contains a valid Epic session (GameUserSettings.ini marker).
    var liveIni = Path.Combine(savedPath, "Config", "Windows", "GameUserSettings.ini");
    if (!string.IsNullOrEmpty(currentProfileName) &&
        !string.Equals(currentProfileName, selected.Name, StringComparison.OrdinalIgnoreCase) &&
        IsEpicSessionPresent(savedPath))
        {
        if (File.Exists(liveIni))
        {
            var currentProfilePath = GetCanonicalProfilePath(currentProfileName);
            TraceStep($"AUTO-SAVE: Backing up live session '{currentProfileName}' from '{savedPath}' to '{currentProfilePath}'.");
            Directory.CreateDirectory(currentProfilePath);
            setStatus?.Invoke("Копіюємо дані поточного акаунта...");
            CopyDirectory(savedPath, currentProfilePath, overwrite: true, null, () => hadSkips = true, () => hadCriticalSkips = true, 500);
        }
        else
        {
            TraceStep("AUTO-SAVE SKIPPED: live GameUserSettings.ini missing in Saved. Protecting existing backup.");
        }
        }

        // Step 2b: validate target backup.
    if (!Directory.Exists(targetProfilePath))
        throw new DirectoryNotFoundException("Error: Backup folder for this account is missing from disk.");
    if (!IsProfileValid(targetProfilePath))
        throw new InvalidOperationException("Error: Backup is corrupted or empty. Switch aborted.");

        // Step 2c: backup live Saved via rename BEFORE clearing anything.
    string? savedBackupBeforeSwitch = null;
    if (Directory.Exists(savedPath) && Directory.GetFileSystemEntries(savedPath).Length > 0)
    {
        savedBackupBeforeSwitch = savedPath + "_BACKUP_BEFORE_SWITCH";
        int attempts = 0;
        bool moved = false;

        while (!moved && attempts < 3)
        {
            attempts++;
            try
            {
                if (Directory.Exists(savedBackupBeforeSwitch))
                {
                    TraceStep($"BACKUP LIVE: removing old backup '{savedBackupBeforeSwitch}' before new move.");
                    Directory.Delete(savedBackupBeforeSwitch, recursive: true);
                }

                TraceStep($"BACKUP LIVE: attempt {attempts} moving '{savedPath}' to '{savedBackupBeforeSwitch}'.");
                Directory.Move(savedPath, savedBackupBeforeSwitch);
                moved = true;
            }
            catch (Exception ex)
            {
                TraceStep($"BACKUP LIVE FAILED (attempt {attempts}): {ex.GetType().Name}: {ex.Message}");
                if (attempts >= 3)
                    break;
                System.Threading.Thread.Sleep(1000);
            }
        }

        if (!moved)
            throw new InvalidOperationException("Failed to create a backup of the current session. Switch aborted.");
    }

        // Step 3: clear ONLY AppData Saved + its Webcache/EOS, never .\\Profiles.
        EnsureSavedFolderRemoved(savedPath);
        var savedParentDirForWebcache = Path.GetDirectoryName(savedPath);
        if (!string.IsNullOrWhiteSpace(savedParentDirForWebcache))
        {
            var webcachePath = Path.Combine(savedParentDirForWebcache, "Webcache");
            EnsureSavedFolderRemoved(webcachePath);
        }
        EnsureSavedFolderRemoved(EpicOnlineServicesPath);

        // Step 4: copy selected backup into AppData Saved.
    setStatus?.Invoke("Застосовуємо профіль...");
    TraceStep($"APPLY PROFILE: Copying from '{targetProfilePath}' to '{savedPath}'.");
        Directory.CreateDirectory(savedPath);
        CopyDirectory(targetProfilePath, savedPath, overwrite: true, LogLockedFileToStatus, () => hadSkips = true, () => hadCriticalSkips = true, 500);

        // Verify copy success: Saved\Config\Windows\GameUserSettings.ini must exist, otherwise rollback.
    var savedConfigIni = Path.Combine(savedPath, "Config", "Windows", "GameUserSettings.ini");
    if (!File.Exists(savedConfigIni))
        {
            // Rollback to backup if present
            if (!string.IsNullOrEmpty(savedBackupBeforeSwitch) && Directory.Exists(savedBackupBeforeSwitch))
            {
                try
                {
                TraceStep("VERIFY FAILED: GameUserSettings.ini missing in Saved after copy. Starting rollback.");
                    EnsureSavedFolderRemoved(savedPath);
                    Directory.Move(savedBackupBeforeSwitch, savedPath);
                }
                catch { /* best effort rollback */ }
            }
            throw new InvalidOperationException("Switch failed: Saved Config is missing after copy. Your previous session was preserved.");
        }

        var savedParentDir2 = Path.GetDirectoryName(savedPath);
        if (!string.IsNullOrWhiteSpace(savedParentDir2))
        {
            var webcacheSource = Path.Combine(_profilesDirectory, selected.Name + "_Webcache");
            var webcacheDest = Path.Combine(savedParentDir2, "Webcache");
            if (Directory.Exists(webcacheSource))
            {
                Directory.CreateDirectory(webcacheDest);
                CopyDirectory(webcacheSource, webcacheDest, overwrite: true, null, () => hadSkips = true, () => hadCriticalSkips = true, 500);
            }
        }

        // Step 4c: new profile is fully applied; old backup of Saved no longer needed.
    if (!string.IsNullOrEmpty(savedBackupBeforeSwitch) && Directory.Exists(savedBackupBeforeSwitch))
    {
        TraceStep($"SUCCESS: Switch to '{selected.Name}' completed. Cleaning backup '{savedBackupBeforeSwitch}'.");
        try { Directory.Delete(savedBackupBeforeSwitch, recursive: true); } catch { }
    }

        var eosProfile = Path.Combine(targetProfilePath, "EpicOnlineServices");
        if (Directory.Exists(eosProfile))
        {
            try
            {
                var eosTargetDir = Path.GetDirectoryName(EpicOnlineServicesPath);
                if (!string.IsNullOrWhiteSpace(eosTargetDir))
                {
                    EnsureDestinationParentExists(EpicOnlineServicesPath);
                    Directory.CreateDirectory(eosTargetDir);
                    CopyDirectory(eosProfile, EpicOnlineServicesPath, overwrite: true, LogLockedFileToStatus, () => hadSkips = true, () => hadCriticalSkips = true, retryDelayMs: 500);
                }
            }
            catch (IOException) { hadSkips = true; hadCriticalSkips = true; }
            catch (UnauthorizedAccessException) { hadSkips = true; hadCriticalSkips = true; }
        }

        return (hadSkips, hadCriticalSkips);
    }

    /// <summary>True for .log, .tmp — skip silently. Session files (cookies, tokens) are critical.</summary>
    private static bool IsNonCriticalLockFile(string extension, string fileName)
    {
        if (string.Equals(extension, ".log", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(extension, ".tmp", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".temp", StringComparison.OrdinalIgnoreCase)) return true;
        if (fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
            fileName.EndsWith(".temp", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Strict profile validity check: Config\Windows(Editor)\GameUserSettings.ini must exist and be non-empty.</summary>
    private static bool IsProfileValid(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            TraceStep($"IsProfileValid: path missing or empty: '{path}'");
            return false;
        }
        try
        {
            var iniPath = GetConfigPath(path);
            if (iniPath is null)
            {
                TraceStep($"IsProfileValid: GameUserSettings.ini NOT FOUND in any of Config\\Windows or Config\\WindowsEditor under '{path}'");
                return false;
            }
            var info = new FileInfo(iniPath);
            if (info.Length <= 0)
            {
                TraceStep($"IsProfileValid: GameUserSettings.ini has zero length in '{iniPath}'");
                return false;
            }
            TraceStep($"IsProfileValid: OK for '{path}' (GameUserSettings.ini at '{iniPath}', size={info.Length} bytes)");
            return true;
        }
        catch
        {
            TraceStep($"IsProfileValid: exception while checking '{path}'");
            return false;
        }
    }

    /// <summary>
    /// Resolves GameUserSettings.ini path relative to a Saved/config root by probing multiple subfolders.
    /// Order: WindowsEditor, Windows, WindowsNoEditor.
    /// Returns full path to ini if found, otherwise null.
    /// </summary>
    private static string? GetConfigPath(string baseSavedPath)
    {
        if (string.IsNullOrWhiteSpace(baseSavedPath) || !Directory.Exists(baseSavedPath))
            return null;

        string[] subfolders = { "WindowsEditor", "Windows", "WindowsNoEditor" };
        foreach (var sub in subfolders)
        {
            var candidate = Path.Combine(baseSavedPath, "Config", sub, "GameUserSettings.ini");
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    /// <summary>Checks if Epic session in Saved is present (uses Config\Windows*(Editor)\GameUserSettings.ini as marker).</summary>
    private static bool IsEpicSessionPresent(string savedPath)
    {
        if (string.IsNullOrWhiteSpace(savedPath) || !Directory.Exists(savedPath))
        {
            TraceStep($"IsEpicSessionPresent: Saved path missing or empty: '{savedPath}'");
            return false;
        }

        try
        {
            var iniPath = GetConfigPath(savedPath);
            if (iniPath is null)
            {
                TraceStep($"Session validation failed: GameUserSettings.ini not found under '{savedPath}\\Config\\Windows(Editor)'");
                return false;
            }

            TraceStep($"IsEpicSessionPresent: OK (found GameUserSettings.ini at '{iniPath}').");
            return true;
        }
        catch
        {
            TraceStep($"IsEpicSessionPresent: exception while checking '{savedPath}'");
            return false;
        }
    }

    /// <summary>True if a locked file can be skipped without failing the copy (e.g. .log or inside Webcache).</summary>
    private static bool ShouldSkipLockedSilently(FileInfo file)
    {
        var ext = Path.GetExtension(file.Name);
        if (IsNonCriticalLockFile(ext, file.Name)) return true;
        if (file.FullName.IndexOf("Webcache", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private void LogLockedFileToStatus(string message)
    {
        Dispatcher.InvokeAsync(() => SetStatus(message));
    }

    /// <summary>
    /// Atomic copy: each File.Copy in try-catch.
    /// .log and webcache files: skip on lock, never throw.
    /// Other files: retry up to 5 times (pause via retryDelayMs) before treating as skipped/critical.
    /// </summary>
    private static void CopyDirectory(string sourceDir, string destinationDir, bool overwrite,
        Action<string>? onLockedFile = null, Action? onAnySkip = null, Action? onCriticalSkip = null, int retryDelayMs = 0)
    {
        var source = new DirectoryInfo(sourceDir);
        if (!source.Exists) throw new DirectoryNotFoundException("Not found: " + sourceDir);
        EnsureDestinationParentExists(destinationDir);
        Directory.CreateDirectory(destinationDir);
        foreach (var file in source.GetFiles())
        {
            var destPath = Path.Combine(destinationDir, file.Name);
            bool copied = false;
            int attempts = 0;
            while (!copied && attempts < 5)
            {
                try
                {
                    file.CopyTo(destPath, overwrite);
                    copied = true;
                }
                catch (IOException ex)
                {
                    attempts++;
                    if (ShouldSkipLockedSilently(file))
                    {
                        System.Diagnostics.Debug.WriteLine("Skipping locked file: " + file.FullName);
                        TryLogSkippedFile(file.FullName, $"locked / non-critical (IOException, attempt={attempts}, message={ex.Message})");
                        onAnySkip?.Invoke();
                        break;
                    }
                    if (attempts >= 5 || retryDelayMs <= 0)
                    {
                        TraceStep($"CopyDirectory: IOException after {attempts} attempts for '{file.FullName}': {ex.Message}");
                        break;
                    }
                    System.Threading.Thread.Sleep(retryDelayMs);
                }
                catch (UnauthorizedAccessException ex)
                {
                    attempts++;
                    if (ShouldSkipLockedSilently(file))
                    {
                        System.Diagnostics.Debug.WriteLine("Skipping locked file: " + file.FullName);
                        TryLogSkippedFile(file.FullName, $"locked / non-critical (UnauthorizedAccess, attempt={attempts}, message={ex.Message})");
                        onAnySkip?.Invoke();
                        break;
                    }
                    if (attempts >= 5 || retryDelayMs <= 0)
                    {
                        TraceStep($"CopyDirectory: UnauthorizedAccessException after {attempts} attempts for '{file.FullName}': {ex.Message}");
                        break;
                    }
                    System.Threading.Thread.Sleep(retryDelayMs);
                }
            }
            if (!copied)
            {
                var ext = Path.GetExtension(file.Name);
                var silent = IsNonCriticalLockFile(ext, file.Name);
                if (silent)
                {
                    System.Diagnostics.Debug.WriteLine($"[CopyDirectory] skip: {file.FullName}");
                    TryLogSkippedFile(file.FullName, "silent skip");
                }
                else
                {
                    onLockedFile?.Invoke("Ігноруємо заблоковані логи...");
                    onCriticalSkip?.Invoke();
                    System.Diagnostics.Debug.WriteLine($"[CopyDirectory] skip (critical): {file.FullName}");
                    TryLogSkippedFile(file.FullName, "critical skip");
                }
                onAnySkip?.Invoke();
            }
        }
        foreach (var sub in source.GetDirectories())
        {
            try
            {
                var subDest = Path.Combine(destinationDir, sub.Name);
                EnsureDestinationParentExists(subDest);
                CopyDirectory(sub.FullName, subDest, overwrite, onLockedFile, onAnySkip, onCriticalSkip, retryDelayMs);
            }
            catch (IOException)
            {
                System.Diagnostics.Debug.WriteLine($"[CopyDirectory] skip folder: {sub.FullName}");
                onCriticalSkip?.Invoke();
                onAnySkip?.Invoke();
                TryLogSkippedFile(sub.FullName, "folder IO exception");
            }
            catch (UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"[CopyDirectory] skip folder (access): {sub.FullName}");
                onCriticalSkip?.Invoke();
                onAnySkip?.Invoke();
                TryLogSkippedFile(sub.FullName, "folder access denied");
            }
        }
    }

    private void UpdateActionsState()
    {
        var hasSelection = lstAccounts.SelectedItem is AccountProfile;
        btnSwitchAccount.IsEnabled = hasSelection;
        btnRenameAccount.IsEnabled = hasSelection;
        btnDeleteAccount.IsEnabled = hasSelection;
    }

    private void SetStatus(string message)
    {
        lblStatus.Text = message;
    }

    private void StartStatusPulse()
    {
        try
        {
            _statusPulseStoryboard ??= (Storyboard)Resources["StatusPulseStoryboard"];
            var anim = (DoubleAnimation)_statusPulseStoryboard.Children[0];
            Storyboard.SetTarget(anim, lblStatus);
            Storyboard.SetTargetProperty(anim, new PropertyPath(UIElement.OpacityProperty));
            _statusPulseStoryboard.Begin();
        }
        catch { }
    }

    private void StopStatusPulse()
    {
        try
        {
            _statusPulseStoryboard?.Stop();
            lblStatus.Opacity = 1;
        }
        catch { }
    }
}
