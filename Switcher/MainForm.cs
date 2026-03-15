using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;

namespace Switcher;

public partial class MainForm : Form
{
    private readonly string _dataDirectory;
    private readonly string _configFilePath;
    private readonly string _profilesDirectory;

    private AppConfig _config = new();
    private List<AccountProfile> _profiles = new();

    // Шлях до EpicOnlineServices (MachineId, токени)
    private readonly string _epicOnlineServicesPath =
        @"C:\ProgramData\Epic\EpicOnlineServices";

    // Для drag функціональності кастомного title bar
    private bool _isDragging = false;
    private Point _dragStartPoint = Point.Empty;

    public MainForm()
    {
        InitializeComponent();

        _dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "EpicAccountSwitcher");
        _configFilePath = Path.Combine(_dataDirectory, "config.json");
        
        // Нова структура: профілі зберігаються в EpicGamesLauncher\Profiles
        var epicLauncherDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EpicGamesLauncher");
        _profilesDirectory = Path.Combine(epicLauncherDir, "Profiles");

        Directory.CreateDirectory(_dataDirectory);
        Directory.CreateDirectory(_profilesDirectory);

        LoadConfig();

        // Автоматичне визначення папки конфігів Epic, якщо користувач ще не вказував
        if (string.IsNullOrWhiteSpace(_config.EpicConfigPath) ||
            !Directory.Exists(_config.EpicConfigPath))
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
        RefreshProfilesList();
    }

    private static string GetEpicConfigPath()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EpicGamesLauncher",
            "Saved");

        return Directory.Exists(path) ? path : string.Empty;
    }

    private void btnBrowseEpicFolder_Click(object sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Вибери папку з конфігами Epic Games (де зберігається сесія).",
            UseDescriptionForTitle = true,
            SelectedPath = _config.EpicConfigPath ?? string.Empty
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _config.EpicConfigPath = dialog.SelectedPath;
            SaveConfig();
            txtEpicFolder.Text = _config.EpicConfigPath;
        }
    }

    private void btnSaveCurrentAsAccount_Click(object sender, EventArgs e)
    {
        if (!EnsureEpicPathSet())
            return;

        var name = txtAccountName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Введи ім'я акаунта.", "Помилка", MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        // Валідація імені для папки
        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            if (name.Contains(ch))
            {
                MessageBox.Show(this, "Ім'я акаунта містить недопустимі символи.", "Помилка",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        try
        {
            // КРИТИЧНО: Вбити лаунчер перед будь-якими файловими операціями
            if (!WaitForEpicToClose())
                return;

            var savedPath = _config.EpicConfigPath!;
            var profilePath = Path.Combine(_profilesDirectory, name);

            // Перевірка: чи є вже акаунт з таким ім'ям
            var existing = _profiles.Find(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                var overwrite = MessageBox.Show(this,
                    $"Акаунт з ім'ям «{name}» вже існує.\nПерезаписати його дані поточним станом Epic?",
                    "Акаунт вже існує",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (overwrite == DialogResult.No)
                {
                    return;
                }

                // Видалити старий профіль
                if (Directory.Exists(profilePath))
                {
                    Directory.Delete(profilePath, recursive: true);
                }
            }

            // FOLDER SWAPPING: Перейменувати Saved → Profiles\[AccountName]
            if (Directory.Exists(savedPath))
            {
                Directory.Move(savedPath, profilePath);
            }
            else
            {
                throw new DirectoryNotFoundException("Папка Saved не знайдена.");
            }

            // Зберегти також EpicOnlineServices (MachineId + токени)
            var eosSource = _epicOnlineServicesPath;
            var eosDest = Path.Combine(profilePath, "EpicOnlineServices");
            if (Directory.Exists(eosSource))
            {
                if (Directory.Exists(eosDest))
                    Directory.Delete(eosDest, recursive: true);
                CopyDirectory(eosSource, eosDest, overwrite: true);
            }

            // Зберегти Webcache folder (prevents 20-min logout) - check if it exists as sibling to Saved
            var savedParentDir = Path.GetDirectoryName(savedPath);
            if (!string.IsNullOrWhiteSpace(savedParentDir))
            {
                var webcacheSource = Path.Combine(savedParentDir, "Webcache");
                var webcacheDest = Path.Combine(_profilesDirectory, name + "_Webcache");
                if (Directory.Exists(webcacheSource))
                {
                    if (Directory.Exists(webcacheDest))
                        Directory.Delete(webcacheDest, recursive: true);
                    CopyDirectory(webcacheSource, webcacheDest, overwrite: true);
                }
            }

            // Створити новий Saved (порожній, Epic створить свої файли)
            Directory.CreateDirectory(savedPath);

            // Оновити профіль
            if (existing != null)
            {
                existing.ProfilePath = profilePath;
            }
            else
            {
                var profile = new AccountProfile
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = name,
                    ProfilePath = profilePath
                };
                _profiles.Add(profile);
            }

            SaveProfiles();
            RefreshProfilesList();

            txtAccountName.Clear();
            MessageBox.Show(this, "Поточний стан Epic збережено як акаунт.", "Готово",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (IOException ioEx) when (ioEx.Message.Contains("being used") || ioEx.Message.Contains("used by another"))
        {
            MessageBox.Show(this, "Папка зайнята. Переконайся, що Epic Games Launcher закритий.", "Помилка",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не вдалося зберегти акаунт:\n" + ex.Message,
                "Помилка", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void btnSwitchAccount_Click(object sender, EventArgs e)
    {
        if (!EnsureEpicPathSet())
            return;

        if (_profiles.Count == 0)
        {
            MessageBox.Show(this, "Немає жодного збереженого акаунта.", "Нема акаунтів",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (lstAccounts.SelectedItem is not AccountProfile selected)
        {
            MessageBox.Show(this, "Вибери акаунт зі списку.", "Помилка",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        BeginSwitchUi("Перемикання акаунта...");

        try
        {
            await System.Threading.Tasks.Task.Run(() =>
            {
                if (!Directory.Exists(selected.ProfilePath))
                {
                    throw new DirectoryNotFoundException("Папка профілю не знайдена. Можливо, її було видалено.");
                }

                // КРИТИЧНО: Вбити лаунчер ПЕРЕД будь-якими файловими операціями
                if (!WaitForEpicToClose())
                {
                    throw new InvalidOperationException("Не вдалося закрити Epic Games Launcher.");
                }

                var savedPath = _config.EpicConfigPath!;
                var targetProfilePath = selected.ProfilePath;

                // Знайти поточний активний профіль (якщо Saved не порожній)
                string? currentProfileName = null;
                if (Directory.Exists(savedPath) && Directory.GetFileSystemEntries(savedPath).Length > 0)
                {
                    // Визначити поточний профіль тільки через LastActiveAccountName (без здогадок)
                    if (!string.IsNullOrWhiteSpace(_config.LastActiveAccountName))
                        currentProfileName = _config.LastActiveAccountName;
                }

                // FOLDER SWAPPING: 
                // 1. Якщо є поточний профіль - перейменувати Saved → Profiles\[CurrentAccount]
                if (!string.IsNullOrEmpty(currentProfileName) && currentProfileName != selected.Name)
                {
                    var currentProfilePath = Path.Combine(_profilesDirectory, currentProfileName);
                    if (Directory.Exists(savedPath))
                    {
                        if (Directory.Exists(currentProfilePath))
                            Directory.Delete(currentProfilePath, recursive: true);
                        Directory.Move(savedPath, currentProfilePath);
                    }

                    // Move Webcache for current profile
                    var savedParentDir = Path.GetDirectoryName(savedPath);
                    if (!string.IsNullOrWhiteSpace(savedParentDir))
                    {
                        var webcacheSource = Path.Combine(savedParentDir, "Webcache");
                        var webcacheDest = Path.Combine(_profilesDirectory, currentProfileName + "_Webcache");
                        if (Directory.Exists(webcacheSource))
                        {
                            if (Directory.Exists(webcacheDest))
                                Directory.Delete(webcacheDest, recursive: true);
                            Directory.Move(webcacheSource, webcacheDest);
                        }
                    }
                }
                else if (Directory.Exists(savedPath))
                {
                    // Якщо не знайдено поточний профіль - просто видалити Saved
                    Directory.Delete(savedPath, recursive: true);
                    
                    // Delete Webcache if exists
                    var savedParentDir = Path.GetDirectoryName(savedPath);
                    if (!string.IsNullOrWhiteSpace(savedParentDir))
                    {
                        var webcachePath = Path.Combine(savedParentDir, "Webcache");
                        if (Directory.Exists(webcachePath))
                            Directory.Delete(webcachePath, recursive: true);
                    }
                }

                // 2. Перейменувати Profiles\[TargetAccount] → Saved
                if (Directory.Exists(targetProfilePath))
                {
                    Directory.Move(targetProfilePath, savedPath);
                }
                else
                {
                    throw new DirectoryNotFoundException($"Профіль «{selected.Name}» не знайдено.");
                }

                // Restore Webcache for target account (prevents 20-min logout)
                var savedParentDir2 = Path.GetDirectoryName(savedPath);
                if (!string.IsNullOrWhiteSpace(savedParentDir2))
                {
                    var webcacheSource = Path.Combine(_profilesDirectory, selected.Name + "_Webcache");
                    var webcacheDest = Path.Combine(savedParentDir2, "Webcache");
                    if (Directory.Exists(webcacheSource))
                    {
                        if (Directory.Exists(webcacheDest))
                            Directory.Delete(webcacheDest, recursive: true);
                        Directory.Move(webcacheSource, webcacheDest);
                    }
                }

                // Відновити EpicOnlineServices для вибраного акаунта
                var eosProfile = Path.Combine(savedPath, "EpicOnlineServices");
                if (Directory.Exists(eosProfile))
                {
                    var eosTargetDir = Path.GetDirectoryName(_epicOnlineServicesPath);
                    if (!string.IsNullOrWhiteSpace(eosTargetDir))
                    {
                        Directory.CreateDirectory(eosTargetDir);
                        if (Directory.Exists(_epicOnlineServicesPath))
                            Directory.Delete(_epicOnlineServicesPath, recursive: true);
                        CopyDirectory(eosProfile, _epicOnlineServicesPath, overwrite: true);
                    }
                }
            });

            EndSwitchUi($"Акаунт «{selected.Name}» активовано.", success: true);
            RestartEpicLauncher();
        }
        catch (IOException ioEx) when (ioEx.Message.Contains("being used") || ioEx.Message.Contains("used by another"))
        {
            EndSwitchUi("Папка зайнята. Переконайся, що Epic Games Launcher закритий.", success: false);
            MessageBox.Show(this, "Папка зайнята. Переконайся, що Epic Games Launcher закритий.", "Помилка",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            EndSwitchUi("Помилка при перемиканні акаунта.", success: false);
            MessageBox.Show(this, "Не вдалося перемкнути акаунт:\n" + ex.Message,
                "Помилка", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }


    private bool WaitForEpicToClose(int maxWaitSeconds = 10)
    {
        KillEpicProcesses();
        
        for (int i = 0; i < maxWaitSeconds * 2; i++)
        {
            var processes = Process.GetProcessesByName("EpicGamesLauncher");
            var webHelpers = Process.GetProcessesByName("EpicWebHelper");
            
            if (processes.Length == 0 && webHelpers.Length == 0)
            {
                System.Threading.Thread.Sleep(500); // Додаткова пауза для звільнення файлів
                return true;
            }
            
            System.Threading.Thread.Sleep(500);
        }
        
        return false;
    }

    private void btnRenameAccount_Click(object sender, EventArgs e)
    {
        if (lstAccounts.SelectedItem is not AccountProfile selected)
        {
            MessageBox.Show(this, "Вибери акаунт, який хочеш перейменувати.", "Помилка",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var newName = txtAccountName.Text.Trim();
        if (string.IsNullOrWhiteSpace(newName))
        {
            MessageBox.Show(this, "Введи нове ім'я акаунта в поле внизу.", "Помилка",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Валідація на недопустимі символи у файлових іменах
        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            if (newName.Contains(ch))
            {
                MessageBox.Show(this, "Ім'я акаунта містить недопустимі символи.", "Помилка",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        // Перевірка, щоб не було дубліката іншого акаунта
        var other = _profiles.Find(p =>
            !string.Equals(p.Id, selected.Id, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Name, newName, StringComparison.OrdinalIgnoreCase));
        if (other != null)
        {
            MessageBox.Show(this, "Акаунт з таким ім'ям вже існує.", "Помилка",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            // Перейменувати папку на диску
            var oldPath = selected.ProfilePath;
            var newPath = Path.Combine(_profilesDirectory, newName);

            if (Directory.Exists(oldPath))
            {
                if (Directory.Exists(newPath))
                {
                    throw new IOException($"Папка з ім'ям «{newName}» вже існує.");
                }

                Directory.Move(oldPath, newPath);
                selected.ProfilePath = newPath;
            }

            selected.Name = newName;
            SaveProfiles();
            RefreshProfilesList();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не вдалося перейменувати акаунт:\n" + ex.Message,
                "Помилка", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void btnDeleteAccount_Click(object sender, EventArgs e)
    {
        if (lstAccounts.SelectedItem is not AccountProfile selected)
        {
            MessageBox.Show(this, "Вибери акаунт, який хочеш видалити.", "Помилка",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var confirm = MessageBox.Show(this,
            $"Точно видалити акаунт «{selected.Name}»?\nЙого локальна копія конфігів теж буде видалена.",
            "Підтвердження видалення",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (confirm == DialogResult.No)
            return;

        _profiles.RemoveAll(p => string.Equals(p.Id, selected.Id, StringComparison.OrdinalIgnoreCase));
        SaveProfiles();

        try
        {
            // Спробувати попередньо зупинити лаунчер, щоб розблокувати файли
            KillEpicProcesses();

            if (Directory.Exists(selected.ProfilePath))
            {
                Directory.Delete(selected.ProfilePath, recursive: true);
            }
        }
        catch
        {
            // Якщо не вдалося видалити папку профілю — не падаємо, просто ігноруємо
        }

        RefreshProfilesList();
        txtAccountName.Clear();
    }

    private void lstAccounts_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (lstAccounts.SelectedItem is AccountProfile selected)
        {
            txtAccountName.Text = selected.Name;
        }
    }

    private async void btnLogout_Click(object sender, EventArgs e)
    {
        if (!EnsureEpicPathSet())
            return;

        var confirm = MessageBox.Show(this,
            "Вийти з поточного акаунта Epic?\nБудуть видалені локальні дані сесії (конфіги лаунчера).",
            "Вийти з акаунта",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.No)
            return;

        BeginSwitchUi("Вихід з акаунта...");

        // КРИТИЧНО: Вбити лаунчер ПЕРЕД будь-якими файловими операціями
        KillEpicProcesses();
        System.Threading.Thread.Sleep(500); // Невелика пауза для завершення процесів

        try
        {
            await System.Threading.Tasks.Task.Run(() =>
            {
                // Резервна копія поточного стану перед виходом (тільки потрібні папки)
                try
                {
                    if (Directory.Exists(_config.EpicConfigPath))
                    {
                        var backupDirName = "logout_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                        var backupDir = Path.Combine(_profilesDirectory, backupDirName);
                        CopyEpicSession(_config.EpicConfigPath!, backupDir);
                    }
                }
                catch
                {
                    // Якщо бекап не вийшов — не критично, просто продовжуємо
                }

                // Очищення папки конфігів Epic (повне видалення Saved)
                if (Directory.Exists(_config.EpicConfigPath))
                {
                    try
                    {
                        Directory.Delete(_config.EpicConfigPath!, recursive: true);
                        Directory.CreateDirectory(_config.EpicConfigPath!);
                    }
                    catch
                    {
                        // Якщо не вдалося видалити - спробувати видалити окремі папки
                        try
                        {
                            foreach (var dir in Directory.GetDirectories(_config.EpicConfigPath!))
                            {
                                try
                                {
                                    Directory.Delete(dir, recursive: true);
                                }
                                catch { }
                            }
                            foreach (var file in Directory.GetFiles(_config.EpicConfigPath!))
                            {
                                try
                                {
                                    File.Delete(file);
                                }
                                catch { }
                            }
                        }
                        catch { }
                    }
                }
            });

            EndSwitchUi("Вихід з акаунта виконано.", success: true);
            RestartEpicLauncher();
        }
        catch (Exception ex)
        {
            EndSwitchUi("Не вдалося вийти з акаунта.", success: false);
            MessageBox.Show(this,
                "Не вдалося вийти з акаунта:\n" + ex.Message,
                "Помилка", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RestartEpicLauncher()
    {
        try
        {
            // Спробувати завершити запущені процеси лаунчера
            KillEpicProcesses();

            // Невелика пауза, щоб процеси встигли завершитися
            System.Threading.Thread.Sleep(1500);

            // Якщо шлях до лаунчера не збережено в конфігу – спробувати стандартні
            var candidates = new List<string>();

            if (!string.IsNullOrWhiteSpace(_config.EpicLauncherPath))
            {
                candidates.Add(_config.EpicLauncherPath);
            }

            candidates.Add(@"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe");
            candidates.Add(@"C:\Program Files\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe");

            string? foundPath = null;
            foreach (var path in candidates)
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    foundPath = path;
                    break;
                }
            }

            if (foundPath == null)
            {
                MessageBox.Show(this,
                    "Не вдалося знайти EpicGamesLauncher.exe.\nЗапусти лаунчер вручну.\n" +
                    "Якщо хочеш, можу оновити програму так, щоб ти міг вказати шлях до лаунчера в налаштуваннях.",
                    "Запуск лаунчера",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _config.EpicLauncherPath = foundPath;
            SaveConfig();

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = foundPath,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Не вдалося запустити Epic Games Launcher автоматично:\n" + ex.Message +
                    "\nЗапусти його вручну.",
                    "Помилка запуску лаунчера",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        catch
        {
            // Якщо щось пішло зовсім не так — просто мовчки ігноруємо,
            // щоб не ламати основну логіку перемикання / виходу.
        }
    }

    private static void KillEpicProcesses()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("EpicGamesLauncher"))
            {
                try { p.Kill(); } catch { }
            }

            foreach (var p in Process.GetProcessesByName("EpicWebHelper"))
            {
                try { p.Kill(); } catch { }
            }
        }
        catch
        {
            // Ігноруємо помилки при завершенні процесів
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
        catch
        {
            _config = new AppConfig();
        }

        txtEpicFolder.Text = _config.EpicConfigPath ?? string.Empty;
    }

    private void SaveConfig()
    {
        var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        File.WriteAllText(_configFilePath, json);
    }

    private void LoadProfiles()
    {
        var accountsFile = Path.Combine(_dataDirectory, "accounts.json");
        if (!File.Exists(accountsFile))
        {
            _profiles = new List<AccountProfile>();
            return;
        }

        try
        {
            var json = File.ReadAllText(accountsFile);
            _profiles = JsonSerializer.Deserialize<List<AccountProfile>>(json) ?? new List<AccountProfile>();
        }
        catch
        {
            _profiles = new List<AccountProfile>();
        }
    }

    private void SaveProfiles()
    {
        var accountsFile = Path.Combine(_dataDirectory, "accounts.json");
        var json = JsonSerializer.Serialize(_profiles, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        File.WriteAllText(accountsFile, json);
    }

    private void RefreshProfilesList()
    {
        var previouslySelectedId = (lstAccounts.SelectedItem as AccountProfile)?.Id;
        var previousScrollPosition = lstAccounts.TopIndex;

        lstAccounts.BeginUpdate();
        try
        {
            // Only update DataSource if the count changed - prevents unnecessary redraws
            int currentCount = lstAccounts.Items.Count;
            bool countChanged = currentCount != _profiles.Count;

            if (countChanged)
            {
                // Count changed - need to rebuild the list
                lstAccounts.DataSource = null;
                lstAccounts.DisplayMember = nameof(AccountProfile.Name);
                lstAccounts.ValueMember = nameof(AccountProfile.Id);
                lstAccounts.DataSource = _profiles;
            }
            else
            {
                // Count unchanged - just refresh the existing items to update names
                // This keeps scroll position and prevents flicker
                lstAccounts.Refresh();
            }

            // Restore selection
            if (previouslySelectedId != null)
            {
                var index = _profiles.FindIndex(p => p.Id == previouslySelectedId);
                if (index >= 0 && index < lstAccounts.Items.Count)
                {
                    lstAccounts.SelectedIndex = index;
                }
            }

            // Restore scroll position
            if (previousScrollPosition >= 0 && previousScrollPosition < lstAccounts.Items.Count)
            {
                lstAccounts.TopIndex = previousScrollPosition;
            }
        }
        finally
        {
            lstAccounts.EndUpdate();
        }

        UpdateActionsState();
    }

    private bool EnsureEpicPathSet()
    {
        if (!string.IsNullOrWhiteSpace(_config.EpicConfigPath) &&
            Directory.Exists(_config.EpicConfigPath))
        {
            return true;
        }

        MessageBox.Show(this,
            "Спочатку вкажи папку з конфігами Epic Games (кнопка «...». Зазвичай це ProgramData або LocalAppData).",
            "Потрібен шлях до конфігів",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
        return false;
    }

    private static void CopyDirectory(string sourceDir, string destinationDir, bool overwrite)
    {
        var source = new DirectoryInfo(sourceDir);
        if (!source.Exists)
            throw new DirectoryNotFoundException($"Не знайдено папку: {sourceDir}");

        Directory.CreateDirectory(destinationDir);

        foreach (var file in source.GetFiles())
        {
            var targetFilePath = Path.Combine(destinationDir, file.Name);
            try
            {
                file.CopyTo(targetFilePath, overwrite);
            }
            catch
            {
                // Якщо файл зайнятий або недоступний — пропускаємо
            }
        }

        foreach (var subDir in source.GetDirectories())
        {
            var newDestinationDir = Path.Combine(destinationDir, subDir.Name);
            CopyDirectory(subDir.FullName, newDestinationDir, overwrite);
        }
    }

    /// <summary>
    /// Копіює всю папку Saved (використовується для бекапів).
    /// </summary>
    private static void CopyEpicSession(string source, string destination)
    {
        if (!Directory.Exists(source))
            return;

        if (Directory.Exists(destination))
        {
            try
            {
                Directory.Delete(destination, recursive: true);
            }
            catch
            {
                // Якщо не вдалося видалити - продовжуємо
            }
        }

        Directory.CreateDirectory(destination);
        CopyDirectory(source, destination, overwrite: true);
    }

    // ==== ВІЗУАЛЬНІ / UX МЕТОДИ ====

    private void MainForm_Shown(object? sender, EventArgs e)
    {
        if (Opacity <= 0.01)
        {
            Opacity = 0.01;
            fadeInTimer.Start();
        }
    }

    private void FadeInTimer_Tick(object? sender, EventArgs e)
    {
        if (Opacity >= 1)
        {
            Opacity = 1;
            fadeInTimer.Stop();
            return;
        }
        Opacity += 0.08;
    }

    private void HoverAnimationTimer_Tick(object? sender, EventArgs e)
    {
        lstAccounts.Invalidate();
    }

    // ==== DRAG FUNCTIONALITY FOR CUSTOM TITLE BAR ====

    private void TitleBar_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _isDragging = true;
            _dragStartPoint = new Point(e.X, e.Y);
        }
    }

    private void TitleBar_MouseMove(object? sender, MouseEventArgs e)
    {
        if (_isDragging)
        {
            Point currentPoint = PointToScreen(e.Location);
            Location = new Point(currentPoint.X - _dragStartPoint.X, currentPoint.Y - _dragStartPoint.Y);
        }
    }

    private void TitleBar_MouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _isDragging = false;
        }
    }

    private void PanelShadow_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
            new Rectangle(0, 0, e.ClipRectangle.Width, 8),
            Color.FromArgb(60, 0, 0, 0),
            Color.Transparent,
            90f);

        g.FillRectangle(brush, 0, e.ClipRectangle.Height - 8, e.ClipRectangle.Width, 8);
    }

    private void LstAccounts_SelectionChangedVisual(object? sender, EventArgs e)
    {
        UpdateActiveAccountLabel();
        UpdateActionsState();
    }

    private void UpdateActiveAccountLabel()
    {
        if (lstAccounts.SelectedItem is AccountProfile selected)
        {
            lblActiveAccount.Text = $"Активний акаунт: {selected.Name}";
        }
        else
        {
            lblActiveAccount.Text = "Активний акаунт: немає";
        }
    }

    private void UpdateActionsState()
    {
        bool hasSelection = lstAccounts.SelectedItem is AccountProfile;
        bool hasAny = _profiles.Count > 0;

        btnSwitchAccount.Enabled = hasSelection;
        btnRenameAccount.Enabled = hasSelection;
        btnDeleteAccount.Enabled = hasSelection;
        btnLogout.Enabled = true;
    }

    private void BeginSwitchUi(string message)
    {
        lblStatus.Text = message;
        lblStatus.ForeColor = ColorTranslator.FromHtml("#A0A0C0");
        progressSwitch.Visible = true;
        progressSwitch.Style = ProgressBarStyle.Marquee;
    }

    private void EndSwitchUi(string message, bool success)
    {
        progressSwitch.Visible = false;
        lblStatus.Text = message;
        lblStatus.ForeColor = success
            ? ColorTranslator.FromHtml("#A0E6A0")
            : ColorTranslator.FromHtml("#FF5C6C");

        var t = new System.Windows.Forms.Timer { Interval = 2500 };
        t.Tick += (s, e) =>
        {
            lblStatus.ForeColor = ColorTranslator.FromHtml("#A0A0C0");
            t.Stop();
            t.Dispose();
        };
        t.Start();
    }
}

public class AppConfig
{
    public string? EpicConfigPath { get; set; }
    public string? EpicLauncherPath { get; set; }
    public string LastActiveAccountName { get; set; } = string.Empty;
}

public class AccountProfile
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ProfilePath { get; set; } = string.Empty;

    public override string ToString() => Name;
}


