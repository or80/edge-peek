// EdgePeek —— 桌面拖放启动条（自研 Peek，免安装单文件）
// 拖任意文件/文件夹/网址到面板 → 生成可重命名的快捷方式；面板可拖动、缩放、图钉置顶，配色跟随 Windows 主题。
// 编译：csc /nologo /target:winexe /out:EdgePeek.exe /r:System.dll /r:System.Drawing.dll ^
//       /r:System.Windows.Forms.dll /r:System.Core.dll /r:System.Runtime.Serialization.dll EdgePeek.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EdgePeek
{
    [DataContract]
    public class Entry
    {
        [DataMember(Order = 1)] public string p;
        [DataMember(Order = 2)] public string n;
        [DataMember(Order = 3)] public string g;
    }

    [DataContract]
    public class Group
    {
        [DataMember(Order = 1)] public string id;
        [DataMember(Order = 2)] public string name;
    }

    [DataContract]
    public class PanelState
    {
        [DataMember(Order = 1)] public string id = "main";
        [DataMember(Order = 2)] public string groupId;
        [DataMember(Order = 3)] public string edge = "right";
        [DataMember(Order = 4)] public bool pinned;
        [DataMember(Order = 5)] public int cx = -1;
        [DataMember(Order = 6)] public int cy = -1;
        [DataMember(Order = 7)] public int w;
        [DataMember(Order = 8)] public int h;
        [DataMember(Order = 9)] public int dpi;
    }

    [DataContract]
    public class Config
    {
        [DataMember(Order = 1)] public string edge = "right";
        [DataMember(Order = 2)] public bool auto = false;
        [DataMember(Order = 3)] public List<Entry> items = new List<Entry>();
        [DataMember(Order = 4)] public bool pinned = false;
        [DataMember(Order = 5)] public int cx = -1;
        [DataMember(Order = 6)] public int cy = -1;
        [DataMember(Order = 7)] public int w = 0;     // 用户拖边角改过的尺寸
        [DataMember(Order = 8)] public int h = 0;
        [DataMember(Order = 9)] public int opacity = 98;
        [DataMember(Order = 10)] public int density = 5;
        [DataMember(Order = 11)] public string language = "zh-CN";
        [DataMember(Order = 12)] public bool showDeleteBadges = true;
        [DataMember(Order = 13)] public string theme = "dark-gray";
        [DataMember(Order = 14)] public List<Group> groups = new List<Group>();
        [DataMember(Order = 15)] public List<PanelState> panels = new List<PanelState>();
        [DataMember(Order = 16)] public int dpi;
        [DataMember(Order = 17)] public bool allowDuplicates = false;
    }

    static class L
    {
        static string _language = "zh-CN";
        static readonly Dictionary<string, string[]> Values = new Dictionary<string, string[]>
        {
            { "DropHere", new string[] { "把文件拖到这里\r\n创建快捷方式", "Drop files here\r\nto add them", "Déposez des fichiers\r\npour les ajouter" } },
            { "ShowPanel", new string[] { "显示面板", "Show panel", "Afficher le panneau" } },
            { "ExitApp", new string[] { "退出 EdgePeek", "Exit EdgePeek", "Quitter EdgePeek" } },
            { "Open", new string[] { "打开", "Open", "Ouvrir" } },
            { "Reveal", new string[] { "在资源管理器中显示", "Show in File Explorer", "Afficher dans l’Explorateur" } },
            { "Rename", new string[] { "重命名", "Rename", "Renommer" } },
            { "Remove", new string[] { "移除", "Remove", "Retirer" } },
            { "Yes", new string[] { "是", "Yes", "Oui" } },
            { "No", new string[] { "否", "No", "Non" } },
            { "DragOutRemoveHint", new string[] { "松开后确认移除", "Release to confirm removal", "Relâchez pour confirmer" } },
            { "DragOutRemoveConfirm", new string[] { "移除这个快捷方式？\n原文件不会被删除。", "Remove this shortcut?\nThe original file will not be deleted.", "Retirer ce raccourci ?\nLe fichier d’origine ne sera pas supprimé." } },
            { "NotFound", new string[] { "找不到：\r\n", "Not found:\r\n", "Introuvable :\r\n" } },
            { "CloseConfirm", new string[] { "确定退出 EdgePeek？\n面板中的快捷方式不会被删除。", "Exit EdgePeek?\nYour panel shortcuts will not be deleted.", "Quitter EdgePeek ?\nLes raccourcis du panneau ne seront pas supprimés." } },
            { "ClearConfirm", new string[] { "清空所有图标？（不删除原文件）", "Clear all shortcuts? Original files will not be deleted.", "Effacer toutes les icônes ? Les fichiers d’origine ne seront pas supprimés." } },
            { "EdgePosition", new string[] { "贴边位置", "Screen edge", "Bord de l’écran" } },
            { "Right", new string[] { "右侧", "Right", "Droite" } },
            { "Left", new string[] { "左侧", "Left", "Gauche" } },
            { "Top", new string[] { "顶部", "Top", "Haut" } },
            { "Bottom", new string[] { "底部", "Bottom", "Bas" } },
            { "PinTop", new string[] { "固定在所有窗口最前", "Always on top", "Toujours au premier plan" } },
            { "Opacity", new string[] { "面板不透明度", "Panel opacity", "Opacité du panneau" } },
            { "Opaque", new string[] { "不透明", "Opaque", "Opaque" } },
            { "Skin", new string[] { "皮肤", "Skin", "Apparence" } },
            { "DarkGray", new string[] { "简洁深色", "Simple dark", "Sombre simple" } },
            { "LightGray", new string[] { "简洁浅色", "Simple light", "Clair simple" } },
            { "OceanDark", new string[] { "深海深色", "Deep-sea dark", "Abysse sombre" } },
            { "OceanLight", new string[] { "深海浅色", "Deep-sea light", "Écume claire" } },
            { "AutoStart", new string[] { "开机自启", "Start with Windows", "Lancer avec Windows" } },
            { "ShowDeleteBadges", new string[] { "图标显示删除角标", "Show delete badges", "Afficher les badges de suppression" } },
            { "AllowDuplicates", new string[] { "可添加重复图标", "Allow duplicate shortcuts", "Autoriser les raccourcis en double" } },
            { "ClearAll", new string[] { "清空所有图标", "Clear all shortcuts", "Effacer toutes les icônes" } },
            { "Language", new string[] { "语言", "Language", "Langue" } },
            { "Chinese", new string[] { "简体中文", "简体中文", "简体中文" } },
            { "English", new string[] { "English", "English", "English" } },
            { "French", new string[] { "Français", "Français", "Français" } },
            { "Russian", new string[] { "Русский", "Русский", "Русский" } },
            { "Groups", new string[] { "分组", "Groups", "Groupes" } },
            { "NewGroup", new string[] { "新建分组", "New group", "Nouveau groupe" } },
            { "GroupName", new string[] { "分组名称", "Group name", "Nom du groupe" } },
            { "Ungrouped", new string[] { "未分组", "Ungrouped", "Sans groupe" } },
            { "NewPanel", new string[] { "新建面板", "New panel", "Nouveau panneau" } },
            { "Panels", new string[] { "面板", "Panels", "Panneaux" } },
            { "ClosePanel", new string[] { "关闭此面板", "Close this panel", "Fermer ce panneau" } },
            { "ClosePanelConfirm", new string[] { "关闭这个面板？\n图标和分组会保留。", "Close this panel?\nIcons and groups will be kept.", "Fermer ce panneau ?\nLes icônes et les groupes seront conservés." } },
            { "DeleteGroup", new string[] { "删除分组", "Delete group", "Supprimer le groupe" } },
            { "DeleteGroupConfirm", new string[] { "删除这个分组？\n组内图标会回到未分组。", "Delete this group?\nIts icons will return to Ungrouped.", "Supprimer ce groupe ?\nSes icônes reviendront dans Sans groupe." } },
            { "RenameGroup", new string[] { "重命名分组", "Rename group", "Renommer le groupe" } },
            { "MoveToGroup", new string[] { "移动到分组", "Move to group", "Déplacer vers le groupe" } },
            { "OpenGroup", new string[] { "显示分组", "Show group", "Afficher le groupe" } },
            { "RunGroup", new string[] { "一键运行组", "Run group", "Lancer le groupe" } },
            { "OpenIndependentGroup", new string[] { "打开独立面板", "Open separate panel", "Ouvrir un panneau séparé" } },
            { "ShowAllPanels", new string[] { "显示全部面板", "Show all panels", "Afficher tous les panneaux" } }
        };

        static readonly Dictionary<string, string> RussianValues = new Dictionary<string, string>
        {
            { "DropHere", "Перетащите файлы сюда,\r\nчтобы создать ярлык" },
            { "ShowPanel", "Показать панель" },
            { "ExitApp", "Выйти из EdgePeek" },
            { "Open", "Открыть" },
            { "Reveal", "Показать в проводнике" },
            { "Rename", "Переименовать" },
            { "Remove", "Удалить" },
            { "Yes", "Да" },
            { "No", "Нет" },
            { "DragOutRemoveHint", "Отпустите для удаления" },
            { "DragOutRemoveConfirm", "Удалить этот ярлык?\nИсходный файл не будет удалён." },
            { "NotFound", "Не найдено:\r\n" },
            { "CloseConfirm", "Выйти из EdgePeek?\nЯрлыки на панели не будут удалены." },
            { "ClearConfirm", "Удалить все ярлыки? Исходные файлы не будут удалены." },
            { "EdgePosition", "Положение на экране" },
            { "Right", "Справа" },
            { "Left", "Слева" },
            { "Top", "Сверху" },
            { "Bottom", "Снизу" },
            { "PinTop", "Поверх всех окон" },
            { "Opacity", "Непрозрачность панели" },
            { "Opaque", "Непрозрачная" },
            { "Skin", "Оформление" },
            { "DarkGray", "Простая тёмная" },
            { "LightGray", "Простая светлая" },
            { "OceanDark", "Тёмная глубина" },
            { "OceanLight", "Светлая глубина" },
            { "AutoStart", "Запускать с Windows" },
            { "ShowDeleteBadges", "Показывать значки удаления" },
            { "AllowDuplicates", "Разрешать дубликаты ярлыков" },
            { "ClearAll", "Удалить все ярлыки" },
            { "Language", "Язык" },
            { "Chinese", "简体中文" },
            { "English", "English" },
            { "French", "Français" },
            { "Russian", "Русский" },
            { "Groups", "Группы" },
            { "NewGroup", "Новая группа" },
            { "GroupName", "Название группы" },
            { "Ungrouped", "Без группы" },
            { "NewPanel", "Новая панель" },
            { "Panels", "Панели" },
            { "ClosePanel", "Закрыть эту панель" },
            { "ClosePanelConfirm", "Закрыть эту панель?\nЯрлыки и группы будут сохранены." },
            { "DeleteGroup", "Удалить группу" },
            { "DeleteGroupConfirm", "Удалить эту группу?\nЯрлыки вернутся в раздел «Без группы»." },
            { "RenameGroup", "Переименовать группу" },
            { "MoveToGroup", "Переместить в группу" },
            { "OpenGroup", "Показать группу" },
            { "RunGroup", "Запустить группу" },
            { "OpenIndependentGroup", "Открыть отдельную панель" },
            { "ShowAllPanels", "Показать все панели" }
        };

        public static void SetLanguage(string language)
        {
            _language = language == "en-US" || language == "fr-FR" || language == "ru-RU"
                ? language : "zh-CN";
        }

        public static string T(string key)
        {
            if (_language == "ru-RU")
            {
                string russian;
                if (RussianValues.TryGetValue(key, out russian)) return russian;
            }
            string[] texts;
            if (!Values.TryGetValue(key, out texts)) return key;
            int index = _language == "en-US" ? 1 : (_language == "fr-FR" ? 2 : 0);
            return texts[index];
        }
    }

    sealed class AppRuntime : ApplicationContext
    {
        readonly string _dir;
        readonly List<PeekForm> _forms = new List<PeekForm>();
        readonly List<PeekForm> _flyouts = new List<PeekForm>();
        readonly Dictionary<string, Bitmap> _iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        NotifyIcon _tray;
        Timer _desktopWatch;
        bool _desktopTopMost;
        bool _closing;

        internal string Dir { get { return _dir; } }
        internal Config Config { get; private set; }
        internal int FormCount { get { return _forms.Count; } }
        internal bool Closing { get { return _closing; } }

        internal Bitmap FindIcon(string path)
        {
            Bitmap icon;
            return _iconCache.TryGetValue(path, out icon) ? icon : null;
        }

        internal Bitmap AddIcon(string path, Bitmap icon)
        {
            if (icon == null) return null;
            Bitmap existing;
            if (_iconCache.TryGetValue(path, out existing))
            {
                if (!ReferenceEquals(existing, icon)) icon.Dispose();
                return existing;
            }
            _iconCache.Add(path, icon);
            return icon;
        }

        void DisposeIcons()
        {
            foreach (KeyValuePair<string, Bitmap> icon in _iconCache)
                if (icon.Value != null) icon.Value.Dispose();
            _iconCache.Clear();
        }

        internal AppRuntime(PeekForm first, string dir)
        {
            _dir = dir;
            Config = first.Settings;
            _forms.Add(first);
            first.AttachRuntime(this);
            first._f10HotkeyOwner = true;   // 只有主面板拥有 F10 全局热键
            _tray = first.TrayIcon;
            _tray.ContextMenuStrip = first.BuildTrayMenu();
            _desktopWatch = new Timer();
            _desktopWatch.Interval = 150;
            _desktopWatch.Tick += delegate
            {
                bool desktop = PeekForm.IsDesktopForeground();
                if (desktop == _desktopTopMost) return;
                _desktopTopMost = desktop;
                for (int i = 0; i < _forms.Count; i++)
                    _forms[i].ApplyDesktopTopMost(desktop);
                for (int i = 0; i < _flyouts.Count; i++)
                    _flyouts[i].ApplyDesktopTopMost(desktop);
            };
            _desktopWatch.Start();
        }

        internal void Start()
        {
            for (int i = 1; i < Config.panels.Count; i++)
            {
                PanelState state = Config.panels[i];
                if (state == null || string.IsNullOrEmpty(state.groupId)) continue;
                PeekForm form = new PeekForm(this, state, false);
                _forms.Add(form);
                form.Show();
            }
            if (_forms.Count > 0)
            {
                _forms[0].Show();
                _forms[0].Activate();
            }
        }

        internal void Save()
        {
            if (_forms.Count > 0) _forms[0].WriteConfig();
        }

        internal void RefreshForms()
        {
            for (int i = _forms.Count - 1; i >= 0; i--)
            {
                if (_forms[i].IsDisposed) continue;
                _forms[i].Rebuild();
            }
            for (int i = _flyouts.Count - 1; i >= 0; i--)
            {
                if (_flyouts[i].IsDisposed) continue;
                _flyouts[i].Rebuild();
            }
        }

        internal void RefreshSharedSettings()
        {
            for (int i = _forms.Count - 1; i >= 0; i--)
            {
                if (_forms[i].IsDisposed) continue;
                _forms[i].ApplySharedSettings();
                _forms[i].Rebuild();
            }
            for (int i = _flyouts.Count - 1; i >= 0; i--)
            {
                if (_flyouts[i].IsDisposed) continue;
                _flyouts[i].ApplySharedSettings();
                _flyouts[i].Rebuild();
            }
        }

        internal void ApplyOpacity()
        {
            for (int i = 0; i < _forms.Count; i++)
                if (!_forms[i].IsDisposed) _forms[i].Opacity = ClampConfigOpacity(Config.opacity) / 100.0;
            for (int i = 0; i < _flyouts.Count; i++)
                if (!_flyouts[i].IsDisposed) _flyouts[i].Opacity = ClampConfigOpacity(Config.opacity) / 100.0;
        }

        static int ClampConfigOpacity(int value) { return Math.Max(65, Math.Min(100, value)); }

        internal PanelState NewPanel(string groupId)
        {
            if (FindGroup(groupId) == null) return null;
            PanelState state = new PanelState();
            state.id = Guid.NewGuid().ToString("N");
            state.groupId = groupId;
            PeekForm main = null;
            for (int i = 0; i < _forms.Count; i++)
                if (!_forms[i].IsDisposed) { main = _forms[i]; break; }
            if (main != null)
            {
                state.edge = main.PanelEdge;
                state.pinned = main.PanelPinned;
                state.cx = main.Left + main.S(24);
                state.cy = main.Top + main.S(24);
                state.w = main.Width;
            }
            Config.panels.Add(state);
            Save();
            PeekForm form = new PeekForm(this, state, true);
            _forms.Add(form);
            form.Show();
            return state;
        }

        Group FindGroup(string groupId)
        {
            if (string.IsNullOrEmpty(groupId)) return null;
            for (int i = 0; i < Config.groups.Count; i++)
                if (string.Equals(Config.groups[i].id, groupId, StringComparison.OrdinalIgnoreCase))
                    return Config.groups[i];
            return null;
        }

        internal void OpenGroup(string groupId)
        {
            if (string.IsNullOrEmpty(groupId))
            {
                for (int i = 0; i < _forms.Count; i++)
                {
                    if (_forms[i].IsDisposed || !_forms[i].IsPrimary) continue;
                    _forms[i].RestoreFromTray();
                    _forms[i].Activate();
                    return;
                }
                return;
            }
            if (FindGroup(groupId) == null) return;
            for (int i = 0; i < _forms.Count; i++)
            {
                if (_forms[i].IsDisposed || !string.Equals(_forms[i].GroupId, groupId, StringComparison.OrdinalIgnoreCase)) continue;
                _forms[i].RestoreFromTray();
                _forms[i].Activate();
                return;
            }
            NewPanel(groupId);
        }

        internal void OpenGroupFlyout(string groupId, Control anchor)
        {
            if (FindGroup(groupId) == null) return;
            for (int i = _flyouts.Count - 1; i >= 0; i--)
            {
                PeekForm flyout = _flyouts[i];
                if (flyout.IsDisposed) { _flyouts.RemoveAt(i); continue; }
                if (string.Equals(flyout.GroupId, groupId, StringComparison.OrdinalIgnoreCase))
                {
                    flyout.Activate();
                    return;
                }
                flyout.CloseGroupFlyout();
            }
            PanelState state = new PanelState();
            state.id = "flyout-" + Guid.NewGuid().ToString("N");
            state.groupId = groupId;
            PeekForm flyoutForm = new PeekForm(this, state, true, true, anchor);
            _flyouts.Add(flyoutForm);
            flyoutForm.Show();
        }

        internal void CloseGroupFlyouts()
        {
            for (int i = _flyouts.Count - 1; i >= 0; i--)
            {
                PeekForm flyout = _flyouts[i];
                _flyouts.RemoveAt(i);
                if (!flyout.IsDisposed) flyout.CloseGroupFlyout();
            }
        }

        internal void ShowAll()
        {
            CloseGroupFlyouts();
            for (int i = 0; i < _forms.Count; i++)
                if (!_forms[i].IsDisposed) _forms[i].RestoreFromTray();
            for (int i = 0; i < _forms.Count; i++)
            {
                if (_forms[i].IsDisposed || !_forms[i].IsPrimary) continue;
                _forms[i].Activate();
                break;
            }
        }

        internal PeekForm FindPanelAt(Point point)
        {
            IntPtr window = PeekForm.WindowFromPoint(new PeekForm.NativePoint(point.X, point.Y));
            if (window != IntPtr.Zero) window = PeekForm.GetAncestor(window, PeekForm.GA_ROOT);
            if (window != IntPtr.Zero)
            {
                for (int i = _flyouts.Count - 1; i >= 0; i--)
                {
                    PeekForm form = _flyouts[i];
                    if (!form.IsDisposed && form.Handle == window) return form;
                }
                for (int i = _forms.Count - 1; i >= 0; i--)
                {
                    PeekForm form = _forms[i];
                    if (!form.IsDisposed && form.Handle == window) return form;
                }
            }
            for (int i = _flyouts.Count - 1; i >= 0; i--)
            {
                PeekForm form = _flyouts[i];
                if (!form.IsDisposed && form.Visible && form.Bounds.Contains(point)) return form;
            }
            for (int i = _forms.Count - 1; i >= 0; i--)
            {
                PeekForm form = _forms[i];
                if (!form.IsDisposed && form.Visible && form.Bounds.Contains(point)) return form;
            }
            return null;
        }

        internal void CloseGroupPanels(string groupId)
        {
            for (int i = _flyouts.Count - 1; i >= 0; i--)
            {
                PeekForm flyout = _flyouts[i];
                if (flyout.IsDisposed || !string.Equals(flyout.GroupId, groupId, StringComparison.OrdinalIgnoreCase)) continue;
                _flyouts.RemoveAt(i);
                flyout.CloseGroupFlyout();
            }
            for (int i = _forms.Count - 1; i >= 0; i--)
            {
                PeekForm form = _forms[i];
                if (form.IsDisposed || !string.Equals(form.GroupId, groupId, StringComparison.OrdinalIgnoreCase)) continue;
                form.ExitConfirmed = true;
                form.Close();
            }
        }

        internal void RemoveFlyout(PeekForm form)
        {
            _flyouts.Remove(form);
        }

        internal void RemoveForm(PeekForm form)
        {
            _forms.Remove(form);
            if (ReferenceEquals(form.TrayIcon, _tray)) _tray = null;
            if (_closing) return;
            if (!form.IsPrimary)
            {
                Config.panels.Remove(form.Panel);
                Save();
            }
            if (_forms.Count == 0)
            {
                if (_tray != null) _tray.Visible = false;
                DisposeIcons();
                ExitThread();
            }
        }

        internal void Shutdown()
        {
            if (_closing) return;
            _closing = true;
            if (_tray != null) _tray.Visible = false;
            CloseGroupFlyouts();
            for (int i = _forms.Count - 1; i >= 0; i--)
            {
                PeekForm form = _forms[i];
                if (form.IsDisposed) continue;
                form.ExitConfirmed = true;
                form.Close();
            }
            _forms.Clear();
            if (_desktopWatch != null)
            {
                _desktopWatch.Stop();
                _desktopWatch.Dispose();
                _desktopWatch = null;
            }
            DisposeIcons();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _desktopWatch != null)
            {
                _desktopWatch.Stop();
                _desktopWatch.Dispose();
                _desktopWatch = null;
            }
            if (disposing && _tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }
            if (disposing) DisposeIcons();
            base.Dispose(disposing);
        }
    }

    public class PeekForm : Form
    {
        const uint SHGFI_ICON = 0x100;
        const uint SHGFI_LARGEICON = 0x0;
        const uint SHGFI_JUMBOICON = 0x4;
        const string ShellIdListFormat = "Shell IDList Array";
        const string UrlDropFormat = "UniformResourceLocator";
        const string UriListDropFormat = "text/uri-list";
        const string MozillaUrlDropFormat = "text/x-moz-url";
        const uint SIGDN_FILESYSPATH = 0x80058000;
        const uint SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000;
        const uint SIGDN_NORMALDISPLAY = 0;
        const ushort VT_LPWSTR = 31;
        static readonly Guid IID_IShellItem = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        static readonly Guid IID_IPropertyStore = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
        static readonly DataContractJsonSerializer ConfigSerializer =
            new DataContractJsonSerializer(typeof(Config));
        static readonly PROPERTYKEY PKEY_Tile_SmallLogoPath =
            new PROPERTYKEY(new Guid("86D40B4D-9069-443C-819A-2A54090DCECC"), 2);
        static readonly PROPERTYKEY PKEY_Link_TargetParsingPath =
            new PROPERTYKEY(new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), 2);
        static readonly PROPERTYKEY PKEY_PackageInstallPath =
            new PROPERTYKEY(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 15);
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "EdgePeek";
        const int LOGPIXELSX = 88;
        const int WM_DPICHANGED = 0x02E0;
        const int WM_NCHITTEST = 0x0084;
        const int WM_DISPLAYCHANGE = 0x007E;
        const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13,
                  HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [StructLayout(LayoutKind.Explicit, Size = 272)]
        struct STRRET
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(4)] public IntPtr text32;
            [FieldOffset(8)] public IntPtr text64;
        }

        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder
        {
            [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr context,
                [MarshalAs(UnmanagedType.LPWStr)] string name, out uint eaten,
                out IntPtr pidl, out uint attributes);
            [PreserveSig] int EnumObjects(IntPtr hwnd, uint flags, out IntPtr enumerator);
            [PreserveSig] int BindToObject(IntPtr pidl, IntPtr context, ref Guid riid, out IntPtr value);
            [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr context, ref Guid riid, out IntPtr value);
            [PreserveSig] int CompareIDs(IntPtr parameter, IntPtr first, IntPtr second);
            [PreserveSig] int CreateViewObject(IntPtr hwnd, ref Guid riid, out IntPtr value);
            [PreserveSig] int GetAttributesOf(uint count, IntPtr pidls, ref uint attributes);
            [PreserveSig] int GetUIObjectOf(IntPtr hwnd, uint count, IntPtr pidls,
                ref Guid riid, uint reserved, out IntPtr value);
            [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint flags, out STRRET value);
            [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl,
                [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags, out IntPtr renamed);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler,
                ref Guid riid, out IntPtr value);
            [PreserveSig] int GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
            public PROPERTYKEY(Guid formatId, uint propertyId)
            {
                fmtid = formatId;
                pid = propertyId;
            }
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr pointerValue;
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
            [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
            [PreserveSig] int Commit();
        }

        [DllImport("shell32.dll")]
        static extern int SHBindToParent(IntPtr pidl, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellFolder folder, out IntPtr child);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, EntryPoint = "StrRetToBufW")]
        static extern int StrRetToBuf(ref STRRET value, IntPtr pidl, StringBuilder buffer, uint size);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr context,
            ref Guid riid, out IntPtr item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr context,
            int flags, ref Guid riid, out IPropertyStore store);
        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PROPVARIANT value);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string p, uint a, ref SHFILEINFO fi, uint cb, uint f);
        [DllImport("shell32.dll")]
        static extern IntPtr SHGetFileInfo(IntPtr pidl, uint a, ref SHFILEINFO fi, uint cb, uint f);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdn, StringBuilder name);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool SHGetPathFromIDList(IntPtr pidl, StringBuilder path);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr pidl,
            uint attributesIn, out uint attributesOut);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr memory);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out int dpiX, out int dpiY);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int MessageBoxIndirect(MSGBOXPARAMS parameters);
        [DllImport("user32.dll")] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
            int x, int y, int cx, int cy, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        const int WM_NCLBUTTONDOWN = 0x00A1;
        const int HTCAPTION = 2;
        const int WM_SYSCOMMAND = 0x0112;
        const int SC_MINIMIZE = 0xF020;
        const int WM_SIZE = 0x0005;
        const int SIZE_MINIMIZED = 1;
        const int WM_EXITSIZEMOVE = 0x0232;
        const int WM_HOTKEY = 0x0312;
        const int HOTKEY_F10 = 0x01;
        const uint VK_F10 = 0x79;
        internal bool _f10HotkeyOwner;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_EX_APPWINDOW = 0x00040000;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWCP_ROUND = 2;
        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOMOVE = 0x0002;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint MB_YESNO = 0x00000004;
        const uint MB_ICONQUESTION = 0x00000020;
        const uint MB_DEFBUTTON2 = 0x00000100;
        const uint MB_SETFOREGROUND = 0x00010000;
        const uint MB_SETTOPMOST = 0x00040000;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MSGBOXPARAMS
        {
            public uint cbSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszText;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszCaption;
            public uint dwStyle;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszIcon;
            public uint dwContext;
            public IntPtr lpfnMsgBoxCallback;
            public uint dwLanguageId;
        }

        class Palette
        {
            public Color Top, Bottom, Header, Cell, Hover, Text, Dim, Border, Accent;
            public Color HoverText, HoverLine, TipBack, TipFore, BadgeText;
            public bool ImageBack;
        }

        [DllImport("user32.dll")]
        internal static extern IntPtr WindowFromPoint(NativePoint point);
        [DllImport("user32.dll")]
        internal static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        internal const uint GA_ROOT = 2;

        [StructLayout(LayoutKind.Sequential)]
        internal struct NativePoint
        {
            public int X, Y;
            public NativePoint(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct NativeRect
        {
            public int Left, Top, Right, Bottom;
            public Rectangle ToRectangle()
            {
                return new Rectangle(Left, Top, Math.Max(1, Right - Left), Math.Max(1, Bottom - Top));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct NativeSize
        {
            public int Width, Height;
            public NativeSize(int width, int height) { Width = width; Height = height; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BlendFunction
        {
            public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }

        [DllImport("user32.dll")]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref NativePoint pptDst, ref NativeSize psize, IntPtr hdcSrc,
            ref NativePoint pptSrc, int crKey, ref BlendFunction pblend, int dwFlags);
        [DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr hdc);

        // File.Replace 在部分机器（含开启实时防护时）单次耗时可达数十毫秒。
        // 先用普通复制保留上一版备份，再用 MoveFileEx 原子替换配置，语义等价但通常快 4~5 倍。
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileEx(string existingFileName, string newFileName, uint flags);
        const uint MOVEFILE_REPLACE_EXISTING = 0x1;
        const uint MOVEFILE_WRITE_THROUGH = 0x8;

        // 格子控件：分组格需要自己决定右键行为（单击延时弹菜单 / 双击运行整组），
        // 必须吞掉 WM_CONTEXTMENU，否则右键消息会冒泡到窗体弹出面板菜单。
        sealed class CellPanel : Panel
        {
            internal bool SuppressContextMenu;
            const int WM_CONTEXTMENU = 0x007B;

            protected override void WndProc(ref Message m)
            {
                if (SuppressContextMenu && m.Msg == WM_CONTEXTMENU) return;
                base.WndProc(ref m);
            }
        }

        sealed class DragLineOverlay : Form
        {
            readonly int _glow;
            RectangleF _line;
            RectangleF _hint;
            bool _horizontal;
            bool _deleteHint;
            bool _groupHint;
            RectangleF _groupArea;
            float _pulse;
            Point _lastPresentLocation;
            bool _topmostPlaced;
            Bitmap _surface;
            Graphics _surfaceGraphics;
            IntPtr _memoryDC;
            IntPtr _surfaceBits;
            IntPtr _selectedBits;
            public bool LastUpdateSucceeded { get; private set; }

            public DragLineOverlay(float scale, Form owner)
            {
                _glow = Math.Max(2, (int)Math.Round(2 * scale));
                Owner = owner;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                ControlBox = false;
                MinimizeBox = false;
                MaximizeBox = false;
                Text = "";
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily,
                    SystemFonts.MessageBoxFont.Size * scale, SystemFonts.MessageBoxFont.Style);
                Enabled = false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer, true);
            }

            protected override bool ShowWithoutActivation
            {
                get { return true; }
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x00000080 | 0x00000020 | 0x08000000 | 0x00080000;
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_NCHITTEST)
                {
                    m.Result = new IntPtr(-1);
                    return;
                }
                base.WndProc(ref m);
            }

            protected override void OnPaintBackground(PaintEventArgs e) { }

            public void Position(Rectangle bounds)
            {
                if (Width != bounds.Width) Width = bounds.Width;
                if (Height != bounds.Height) Height = bounds.Height;
                Point screen = Owner.PointToScreen(bounds.Location);
                if (Location != screen)
                {
                    Location = screen;
                    _topmostPlaced = false;
                }
            }

            protected override void OnVisibleChanged(EventArgs e)
            {
                base.OnVisibleChanged(e);
                if (!Visible) _topmostPlaced = false;
            }

            public void RenderDeleteHint(RectangleF area, float pulse)
            {
                _hint = area;
                _deleteHint = true;
                _groupHint = false;
                _pulse = Math.Max(0f, Math.Min(1f, pulse));
                Present();
            }

            public void Render(RectangleF line, bool horizontal, float pulse)
            {
                _line = line;
                _horizontal = horizontal;
                _deleteHint = false;
                _groupHint = false;
                _pulse = Math.Max(0f, Math.Min(1f, pulse));
                Present();
            }

            public void RenderGroup(RectangleF area, float pulse)
            {
                _groupArea = area;
                _groupHint = true;
                _deleteHint = false;
                _pulse = Math.Max(0f, Math.Min(1f, pulse));
                Present();
            }

            void Present()
            {
                if (Width <= 0 || Height <= 0) return;
                if (!IsHandleCreated) CreateControl();
                EnsureSurface();
                _surfaceGraphics.CompositingMode = CompositingMode.SourceCopy;
                _surfaceGraphics.Clear(Color.Transparent);
                _surfaceGraphics.CompositingMode = CompositingMode.SourceOver;
                PaintFeedback(_surfaceGraphics);
                NativePoint destination = new NativePoint(Left, Top);
                NativePoint source = new NativePoint(0, 0);
                NativeSize size = new NativeSize(Width, Height);
                BlendFunction blend = new BlendFunction();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;
                LastUpdateSucceeded = UpdateLayeredWindow(Handle, IntPtr.Zero, ref destination, ref size,
                    _memoryDC, ref source, 0, ref blend, 2);
                if (!Visible) Show();
                if (!_topmostPlaced || _lastPresentLocation != new Point(Left, Top))
                {
                    SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                        SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    _lastPresentLocation = new Point(Left, Top);
                    _topmostPlaced = true;
                }
            }

            void EnsureSurface()
            {
                if (_surface != null && _surface.Width == Width && _surface.Height == Height) return;
                ReleaseSurface();
                _surface = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                _surfaceGraphics = Graphics.FromImage(_surface);
                _memoryDC = CreateCompatibleDC(IntPtr.Zero);
                _surfaceBits = _surface.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
                _selectedBits = SelectObject(_memoryDC, _surfaceBits);
            }

            void ReleaseSurface()
            {
                if (_surfaceGraphics != null)
                {
                    _surfaceGraphics.Dispose();
                    _surfaceGraphics = null;
                }
                if (_memoryDC != IntPtr.Zero)
                {
                    if (_selectedBits != IntPtr.Zero) SelectObject(_memoryDC, _selectedBits);
                    if (_surfaceBits != IntPtr.Zero) DeleteObject(_surfaceBits);
                    DeleteDC(_memoryDC);
                }
                else if (_surfaceBits != IntPtr.Zero) DeleteObject(_surfaceBits);
                if (_surface != null)
                {
                    _surface.Dispose();
                    _surface = null;
                }
                _memoryDC = IntPtr.Zero;
                _surfaceBits = IntPtr.Zero;
                _selectedBits = IntPtr.Zero;
            }

            protected override void Dispose(bool disposing)
            {
                ReleaseSurface();
                base.Dispose(disposing);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                PaintFeedback(e.Graphics);
            }

            void PaintFeedback(Graphics g)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (_deleteHint) { PaintDeleteHint(g); return; }
                if (_groupHint) { PaintGroupHint(g); return; }
                if (_line.Width < 0.5f || _line.Height < 0.5f) return;

                // 插入位置用虚线表示：横排时是竖向虚线，竖排时是横向虚线
                PointF start, end;
                if (_horizontal)
                {
                    float x = _line.Left + _line.Width / 2f;
                    start = new PointF(x, _line.Top);
                    end = new PointF(x, _line.Bottom);
                }
                else
                {
                    float y = _line.Top + _line.Height / 2f;
                    start = new PointF(_line.Left, y);
                    end = new PointF(_line.Right, y);
                }
                using (Pen glow = new Pen(Color.FromArgb((int)(36 * _pulse), 232, 184, 104),
                    Math.Max(4f, _glow * 3f)))
                {
                    glow.StartCap = LineCap.Round;
                    glow.EndCap = LineCap.Round;
                    g.DrawLine(glow, start, end);
                }
                using (Pen pen = new Pen(Color.FromArgb((int)(235 * _pulse), 255, 247, 219),
                    Math.Max(1.5f, _glow)))
                {
                    pen.DashStyle = DashStyle.Dash;
                    pen.DashPattern = new float[] { 3f, 2f };
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, start, end);
                }
            }

            void PaintGroupHint(Graphics g)
            {
                float radius = Math.Max(5f, Math.Min(_groupArea.Width, _groupArea.Height) / 5f);
                using (GraphicsPath path = PeekForm.RoundPath(_groupArea, radius))
                using (SolidBrush brush = new SolidBrush(Color.FromArgb((int)(36 * _pulse), 232, 184, 104)))
                    g.FillPath(brush, path);
                using (GraphicsPath path = PeekForm.RoundPath(_groupArea, radius))
                using (Pen pen = new Pen(Color.FromArgb((int)(235 * _pulse), 244, 202, 122), 1.5f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    pen.DashPattern = new float[] { 4f, 3f };
                    g.DrawPath(pen, path);
                }
            }

            void PaintDeleteHint(Graphics g)
            {
                float radius = Math.Max(4f, Math.Min(_hint.Width, _hint.Height) / 3f);
                using (GraphicsPath path = PeekForm.RoundPath(_hint, radius))
                {
                    using (SolidBrush brush = new SolidBrush(Color.FromArgb((int)(232 * _pulse), 31, 34, 40)))
                        g.FillPath(brush, path);
                    using (Pen pen = new Pen(Color.FromArgb((int)(180 * _pulse), 214, 78, 62), 1f))
                        g.DrawPath(pen, path);
                }

                bool compact = _hint.Width < Font.Size * 14f;
                if (!compact)
                {
                    float iconX = _hint.Left + 16f;
                    float iconY = _hint.Top + _hint.Height / 2f;
                    using (Pen pen = new Pen(Color.FromArgb((int)(255 * _pulse), 240, 112, 92), 1.5f))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, iconX - 6f, iconY - 5f, iconX + 6f, iconY - 5f);
                        g.DrawLine(pen, iconX - 4f, iconY - 8f, iconX + 4f, iconY - 8f);
                        g.DrawLine(pen, iconX - 3f, iconY - 8f, iconX - 3f, iconY - 5f);
                        g.DrawLine(pen, iconX + 3f, iconY - 8f, iconX + 3f, iconY - 5f);
                        g.DrawLines(pen, new PointF[] {
                            new PointF(iconX - 5f, iconY - 4f),
                            new PointF(iconX - 4f, iconY + 7f),
                            new PointF(iconX + 4f, iconY + 7f),
                            new PointF(iconX + 5f, iconY - 4f)
                        });
                        g.DrawLine(pen, iconX - 1.5f, iconY - 1f, iconX - 1.5f, iconY + 4f);
                        g.DrawLine(pen, iconX + 1.5f, iconY - 1f, iconX + 1.5f, iconY + 4f);
                    }
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Near;
                    sf.LineAlignment = StringAlignment.Center;
                    float textLeft = compact ? 8f : 30f;
                    using (SolidBrush brush = new SolidBrush(Color.FromArgb((int)(255 * _pulse), 248, 249, 252)))
                        g.DrawString(L.T("DragOutRemoveHint"), Font, brush,
                            new RectangleF(_hint.Left + textLeft, _hint.Top,
                                _hint.Width - textLeft - 6f, _hint.Height), sf);
                }
            }

            static LinearGradientBrush TaperedBrush(RectangleF bounds, bool horizontal,
                Color color, float alpha)
            {
                float centerX = bounds.X + bounds.Width / 2f;
                float centerY = bounds.Y + bounds.Height / 2f;
                PointF start = horizontal
                    ? new PointF(bounds.Left, centerY)
                    : new PointF(centerX, bounds.Top);
                PointF end = horizontal
                    ? new PointF(bounds.Right, centerY)
                    : new PointF(centerX, bounds.Bottom);
                LinearGradientBrush brush = new LinearGradientBrush(start, end, Color.Transparent, Color.Transparent);
                ColorBlend blend = new ColorBlend();
                blend.Positions = new float[] { 0f, 0.12f, 0.32f, 0.5f, 0.68f, 0.88f, 1f };
                blend.Colors = new Color[] {
                    Color.Transparent,
                    Color.FromArgb((int)(alpha * 0.35f), color),
                    Color.FromArgb((int)(alpha * 0.92f), color),
                    Color.FromArgb((int)alpha, color),
                    Color.FromArgb((int)(alpha * 0.92f), color),
                    Color.FromArgb((int)(alpha * 0.35f), color),
                    Color.Transparent
                };
                brush.InterpolationColors = blend;
                return brush;
            }

        }

        Config _cfg;
        AppRuntime _app;
        PanelState _panel;
        string _dir;
        string _cfgPath;
        bool _standalone;
        bool _activateOnShow = true;
        bool _flyout;
        Control _flyoutAnchor;
        PeekForm _flyoutOwner;
        PeekForm _standaloneGroupFlyout;
        Timer _flyoutDismissTimer;
        bool _rebuilding;
        bool _autoGrowing;
        bool _handlingDpiChange;
        bool _suppressStartupLayout;
        bool _shown;
        bool _hasStartupBounds;
        Rectangle _startupBounds;
        float _s = 1f;
        FlowLayoutPanel _host;
        Panel _grip;
        Point _headerDragStart;
        Point _headerLastClickPoint;
        int _headerLastClickAt;
        bool _headerDragPending;
        Label _pin, _minimizeButton, _closeButton;
        NotifyIcon _tray;
        Timer _desktopWatch;
        bool _desktopTopMost;
        ToolTip _pathTip;
        bool _exitConfirmed;
        ContextMenuStrip _menu;
        ContextMenuStrip _sharedCellMenu;
        Control _contextCell;
        ContextMenuStrip _lastCellMenu;
        Timer _groupMenuTimer;
        Control _groupMenuCell;
        string _groupMenuId;
        Point _groupMenuPoint;
        int _groupMenuClickAt;
        Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Bitmap> _scaledIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> _shellNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Font _cellFont;
        Font _badgeFont;
        Font _menuFont;
        StringFormat _cellFormat;
        StringFormat _badgeFormat;
        Palette _pal;
        GraphicsPath _cellPath;
        GraphicsPath _cellHoverPath;
        GraphicsPath _badgePath;
        bool _horizontal;
        bool _dwmRounded;
        int _layoutColumns;

        // 重建时按条目/分组身份复用格子控件：可见窗口里创建 790 个原生句柄约需 2~3 秒，
        // 复用后只有新增/删除的格子才创建或释放句柄，主题、重命名、排序和分组调整接近零开销。
        sealed class CellState
        {
            public bool group;
            public Entry entry;
            public int index;
            public string path;
            public string name;
            public Bitmap icon;
            public string tipPath;
            public string groupId;
            public string groupName;
            public List<Entry> members;
            public Bitmap[] icons;
            public string countText;
            public Rectangle tileBounds;
            public int columns;
            public int rows;
            public int iconW;
            public int iconH;
            public int startX;
            public int startY;
        }

        readonly Dictionary<Panel, CellState> _cellStates = new Dictionary<Panel, CellState>();
        int _builtCellWidth;
        int _builtCellHeight;
        float _builtScale;
        Dictionary<string, Panel> _handles = new Dictionary<string, Panel>();
        string _resizeDir;
        bool _resizing;
        Point _rsStart;
        Rectangle _rsBounds;
        bool _legacyLayout;
        bool _densityMigration;
        bool _groupsNormalized;
        const string InternalDragFormat = "EdgePeek.Shortcut";
        const string InternalDragIndexFormat = "EdgePeek.Shortcut.Index";
        const string InternalGroupFormat = "EdgePeek.Group";
        Point _cellDragStart;
        int _cellDragIndex = -1;
        string _cellDragPath;
        string _cellDragGroupId;
        string _previewDragPath;
        bool _cellDragActive;
        bool _deleteDraggedOnDrop;
        bool _suppressCellClick;
        bool _dragRemovalConfirmationPending;
        bool _dragRemovalConfirming;
        Timer _cellClickReleaseTimer;
        DragLineOverlay _dragLine;
        Control _lastDragLineCell;
        string _lastDragLinePath;
        int _lastDragLineZone;
        bool _lastDragLineAfter;
        string _lastExternalDropFormats;
        Rectangle _dragLineCurrent;
        Rectangle _dragLineGoal;
        RectangleF _dragLineFrom;
        RectangleF _dragLineHint;
        int _dragLineMoveStarted;
        int _dragLineShownAt;
        bool _dragLineHorizontal;
        bool _dragLineDeleteHint;
        bool _dragLineGroupHint;
        RectangleF _dragLineGroupArea;
        Timer _dragLineTimer;
        Timer _groupDwellTimer;
        Control _groupDwellCell;
        int _groupDwellStarted;
        bool _groupDwellConfirmed;
        const int GroupDwellMs = 400;
        Control _removingCell;
        string _removePath;
        int _removeIndex = -1;
        float _removeProgress;
        int _removeStarted;
        Timer _removeTimer;

        public ContextMenuStrip LastCellMenu { get { return _lastCellMenu; } }
        public Config Settings { get { return _cfg; } }
        internal PanelState Panel { get { return _panel; } }
        internal NotifyIcon TrayIcon { get { return _tray; } }
        internal bool ExitConfirmed { get { return _exitConfirmed; } set { _exitConfirmed = value; } }
        internal bool IsPrimary { get { return string.Equals(_panel.id, "main", StringComparison.OrdinalIgnoreCase); } }
        internal string GroupId { get { return _panel.groupId; } }
        internal bool IsGroupFlyout { get { return _flyout; } }
        internal string PanelTitle
        {
            get
            {
                if (string.IsNullOrEmpty(_panel.groupId)) return "EdgePeek";
                Group group = FindGroup(_panel.groupId);
                return group == null ? "EdgePeek" : group.name;
            }
        }
        internal string PanelEdge
        {
            get { return IsPrimary ? _cfg.edge : _panel.edge; }
            set { if (IsPrimary) _cfg.edge = value; else _panel.edge = value; }
        }
        internal bool PanelPinned
        {
            get { return IsPrimary ? _cfg.pinned : _panel.pinned; }
            set { if (IsPrimary) _cfg.pinned = value; else _panel.pinned = value; }
        }
        internal bool HasSavedPosition
        {
            get { return PanelCX != -1 || PanelCY != -1; }
        }
        internal int PanelCX
        {
            get { return IsPrimary ? _cfg.cx : _panel.cx; }
            set { if (IsPrimary) _cfg.cx = value; else _panel.cx = value; }
        }
        internal int PanelCY
        {
            get { return IsPrimary ? _cfg.cy : _panel.cy; }
            set { if (IsPrimary) _cfg.cy = value; else _panel.cy = value; }
        }
        internal int PanelW
        {
            get { return IsPrimary ? _cfg.w : _panel.w; }
            set { if (IsPrimary) _cfg.w = value; else _panel.w = value; }
        }
        internal int PanelH
        {
            get { return IsPrimary ? _cfg.h : _panel.h; }
            set { if (IsPrimary) _cfg.h = value; else _panel.h = value; }
        }

        internal void AttachRuntime(AppRuntime app)
        {
            _app = app;
            _standalone = false;
            foreach (KeyValuePair<string, Bitmap> icon in _icons)
                _app.AddIcon(icon.Key, icon.Value);
            _icons.Clear();
            if (_desktopWatch != null)
            {
                _desktopWatch.Stop();
                _desktopWatch.Dispose();
                _desktopWatch = null;
            }
        }

        internal void ApplySharedSettings()
        {
            L.SetLanguage(_cfg.language);
            Opacity = ClampOpacity(_cfg.opacity) / 100.0;
            LoadTheme();
            ContextMenuStrip oldFormMenu = _menu;
            _menu = _flyout ? null : BuildFormMenu();
            ContextMenuStrip = _menu;
            if (oldFormMenu != null) oldFormMenu.Dispose();
            if (_flyout) return;
            if (_tray != null)
            {
                ContextMenuStrip oldTrayMenu = _tray.ContextMenuStrip;
                _tray.ContextMenuStrip = BuildTrayMenu();
                if (oldTrayMenu != null) oldTrayMenu.Dispose();
            }
        }

        void RefreshForms()
        {
            if (_app != null) _app.RefreshForms();
            else if (_flyoutOwner != null && !_flyoutOwner.IsDisposed)
            {
                _flyoutOwner.Rebuild();
                Rebuild();
            }
            else Rebuild();
        }

        void StorePanelBounds()
        {
            int dpi = Math.Max(96, (int)Math.Round(_s * 96));
            _panel.cx = Left; _panel.cy = Top; _panel.w = Width; _panel.h = Height;
            _panel.edge = PanelEdge; _panel.pinned = PanelPinned; _panel.dpi = dpi;
            if (IsPrimary)
            {
                _cfg.cx = Left; _cfg.cy = Top; _cfg.w = Width; _cfg.h = Height; _cfg.dpi = dpi;
            }
        }

        Group FindGroup(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _cfg.groups.Count; i++)
                if (string.Equals(_cfg.groups[i].id, id, StringComparison.OrdinalIgnoreCase)) return _cfg.groups[i];
            return null;
        }

        List<Entry> VisibleEntries()
        {
            List<Entry> visible = new List<Entry>();
            for (int i = 0; i < _cfg.items.Count; i++)
            {
                Entry entry = _cfg.items[i];
                if (string.Equals(entry.g ?? "", _panel.groupId ?? "", StringComparison.OrdinalIgnoreCase))
                    visible.Add(entry);
            }
            return visible;
        }

        List<Entry> GroupEntries(string groupId)
        {
            List<Entry> entries = new List<Entry>();
            if (string.IsNullOrEmpty(groupId)) return entries;
            for (int i = 0; i < _cfg.items.Count; i++)
                if (string.Equals(_cfg.items[i].g, groupId, StringComparison.OrdinalIgnoreCase))
                    entries.Add(_cfg.items[i]);
            return entries;
        }

        List<object> VisibleSlots()
        {
            List<object> slots = new List<object>();
            if (!string.IsNullOrEmpty(_panel.groupId))
            {
                List<Entry> entries = GroupEntries(_panel.groupId);
                for (int i = 0; i < entries.Count; i++) slots.Add(entries[i]);
                return slots;
            }
            HashSet<string> shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _cfg.items.Count; i++)
            {
                Entry entry = _cfg.items[i];
                if (string.IsNullOrEmpty(entry.g)) { slots.Add(entry); continue; }
                if (!shown.Add(entry.g)) continue;
                Group group = FindGroup(entry.g);
                if (group != null) slots.Add(group);
            }
            return slots;
        }

        void OpenGroupPanel(string groupId, Control anchor)
        {
            if (_flyout) return;
            if (string.IsNullOrEmpty(groupId))
            {
                if (_app != null) _app.OpenGroup(null);
                else RestoreFromTray();
                return;
            }
            if (FindGroup(groupId) == null) return;
            if (_app != null)
            {
                _app.OpenGroupFlyout(groupId, anchor);
                return;
            }
            if (_standaloneGroupFlyout != null && !_standaloneGroupFlyout.IsDisposed)
                _standaloneGroupFlyout.CloseGroupFlyout();
            _standaloneGroupFlyout = new PeekForm(this, groupId, anchor);
            _standaloneGroupFlyout.Show(this);
        }

        internal static bool IsDesktopForeground()
        {
            StringBuilder name = new StringBuilder(128);
            GetClassName(GetForegroundWindow(), name, name.Capacity);
            return IsDesktopWindowClass(name.ToString());
        }

        static Icon LoadAppIcon()
        {
            return Icon.ExtractAssociatedIcon(typeof(PeekForm).Assembly.Location) ?? SystemIcons.Application;
        }

        public PeekForm(string dir)
        {
            _dir = dir;
            _cfgPath = Path.Combine(dir, "config.json");
            _standalone = true;
            LoadConfig();
            _panel = _cfg.panels[0];
            Initialize();
        }

        internal PeekForm(AppRuntime app, PanelState panel, bool activateOnShow)
            : this(app, panel, activateOnShow, false, null)
        {
        }

        internal PeekForm(AppRuntime app, PanelState panel, bool activateOnShow, bool flyout, Control anchor)
        {
            _app = app;
            _dir = app.Dir;
            _cfgPath = Path.Combine(_dir, "config.json");
            _cfg = app.Config;
            _panel = panel;
            _standalone = false;
            _activateOnShow = activateOnShow;
            _flyout = flyout;
            _flyoutAnchor = anchor;
            L.SetLanguage(_cfg.language);
            Initialize();
        }

        internal PeekForm(PeekForm owner, string groupId, Control anchor)
        {
            _cfg = owner._cfg;
            _dir = owner._dir;
            _cfgPath = owner._cfgPath;
            _panel = new PanelState();
            _panel.id = "flyout-" + Guid.NewGuid().ToString("N");
            _panel.groupId = groupId;
            _standalone = false;
            _flyout = true;
            _flyoutAnchor = anchor;
            _flyoutOwner = owner;
            L.SetLanguage(_cfg.language);
            Initialize();
        }

        static void EnableDpiAwareness()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return;
            }
            catch { }
            try { SetProcessDPIAware(); }
            catch { }
        }

        static int GetPrimaryDpi()
        {
            IntPtr hdc = GetDC(IntPtr.Zero);
            try
            {
                int dpi = GetDeviceCaps(hdc, LOGPIXELSX);
                return dpi > 0 ? dpi : 96;
            }
            finally { ReleaseDC(IntPtr.Zero, hdc); }
        }

        int GetDpiForPoint(Point point, int fallback)
        {
            try
            {
                IntPtr monitor = MonitorFromPoint(new NativePoint(point.X, point.Y), 2);
                int x, y;
                int hr = GetDpiForMonitor(monitor, 0, out x, out y);
                if (monitor != IntPtr.Zero && hr == 0 && x > 0)
                    return x;
            }
            catch { }
            return fallback;
        }

        void MigrateLegacyGeometry(int oldDpi, int newDpi)
        {
            if (_flyout || oldDpi <= 0 || newDpi <= 0 || oldDpi == newDpi ||
                !HasSavedPosition || PanelW <= 0 || PanelH <= 0) return;
            double ratio = newDpi / (double)oldDpi;
            PanelW = Math.Max(1, (int)Math.Round(PanelW * ratio));
            PanelH = Math.Max(1, (int)Math.Round(PanelH * ratio));
            _panel.w = PanelW; _panel.h = PanelH; _panel.dpi = newDpi;
            if (IsPrimary) _cfg.dpi = newDpi;
        }

        Point SavedPositionPoint()
        {
            if (!HasSavedPosition)
            {
                Rectangle primary = Screen.PrimaryScreen.WorkingArea;
                return new Point(primary.Left + primary.Width / 2, primary.Top + primary.Height / 2);
            }
            int halfWidth = Math.Max(1, PanelW) / 2;
            int halfHeight = Math.Max(1, PanelH) / 2;
            return new Point(PanelCX + halfWidth, PanelCY + halfHeight);
        }

        Rectangle PanelWorkingArea()
        {
            if (!HasSavedPosition)
            {
                Rectangle primary = Screen.PrimaryScreen.WorkingArea;
                return primary;
            }
            return Screen.FromPoint(SavedPositionPoint()).WorkingArea;
        }

        internal static Rectangle ClampToWorkingArea(Rectangle bounds, Rectangle area)
        {
            int width = Math.Max(1, Math.Min(bounds.Width, Math.Max(1, area.Width)));
            int height = Math.Max(1, Math.Min(bounds.Height, Math.Max(1, area.Height)));
            int x = width >= area.Width
                ? area.Left
                : Math.Max(area.Left, Math.Min(bounds.X, area.Right - width));
            int y = height >= area.Height
                ? area.Top
                : Math.Max(area.Top, Math.Min(bounds.Y, area.Bottom - height));
            return new Rectangle(x, y, width, height);
        }

        Point InitialDpiPoint()
        {
            if (_flyout && _flyoutAnchor != null && !_flyoutAnchor.IsDisposed)
                return _flyoutAnchor.PointToScreen(new Point(_flyoutAnchor.Width, _flyoutAnchor.Height / 2));
            if (HasSavedPosition) return SavedPositionPoint();
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            return new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        }

        void Initialize()
        {
            int primaryDpi = GetPrimaryDpi();
            int initialDpi = GetDpiForPoint(InitialDpiPoint(), primaryDpi);
            int savedDpi = _panel.dpi > 0 ? _panel.dpi : (IsPrimary ? _cfg.dpi : primaryDpi);
            if (savedDpi <= 0) savedDpi = primaryDpi;
            MigrateLegacyGeometry(savedDpi, initialDpi);
            _panel.dpi = initialDpi;
            if (IsPrimary) _cfg.dpi = initialDpi;
            if (!_flyout && HasSavedPosition && PanelW > 0 && PanelH > 0)
            {
                _startupBounds = new Rectangle(PanelCX, PanelCY, PanelW, PanelH);
                _hasStartupBounds = true;
            }
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = _flyout || PanelPinned;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "EdgePeek";
            Icon = LoadAppIcon();
            DoubleBuffered = true;
            Opacity = ClampOpacity(_cfg.opacity) / 100.0;
            KeyPreview = _flyout;

            // 绝不在构造函数里用 CreateGraphics()：会提前创建句柄，导致 OLE 拖放注册失败
            _s = initialDpi / 96f;
            if (_s <= 0) _s = 1f;
            LoadTheme();

            _host = new FlowLayoutPanel();
            EnableDoubleBuffer(_host);
            _host.Dock = DockStyle.Fill;
            _host.BackColor = _pal.ImageBack ? Color.Transparent : _pal.Bottom;   // 不透明背景，拖动/缩放时不会透出残缺区域；海洋皮肤透明以透出窗体自绘背景图
            _host.WrapContents = true;
            _host.AutoScroll = _flyout;
            _host.Padding = new Padding(S(8));
            _host.Paint += delegate (object sender, PaintEventArgs e)
            {
                PaintBody(e.Graphics, _host.ClientRectangle);
            };
            Controls.Add(_host);

            _grip = new Panel();
            _grip.Dock = DockStyle.Top;
            _grip.Height = S(28);
            _grip.BackColor = _pal.ImageBack ? Color.Transparent : (_flyout ? _pal.Bottom : _pal.Header);
            _grip.Cursor = _flyout ? Cursors.Default : Cursors.SizeAll;
            _grip.Paint += delegate (object sender, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (_flyout)
                {
                    Rectangle titleRect = new Rectangle(S(10), 0, Math.Max(1, _grip.Width - S(20)), _grip.Height);
                    using (Font f = new Font("Segoe UI", 9.5f * _s, FontStyle.Regular))
                    {
                        TextRenderer.DrawText(g, PanelTitle, f, titleRect, _pal.Text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                    }
                    return;
                }
                int iconSize = S(16);
                Rectangle iconRect = new Rectangle(S(10), (_grip.Height - iconSize) / 2, iconSize, iconSize);
                DrawBrandIcon(g, iconRect);
                Rectangle textRect = new Rectangle(S(32), 0, Math.Max(1, _pin.Left - S(38)), _grip.Height);
                using (Font f = new Font("Segoe UI", 9.5f * _s, FontStyle.Regular))
                {
                    if (textRect.Width >= TextRenderer.MeasureText(PanelTitle, f).Width)
                        TextRenderer.DrawText(g, PanelTitle, f, textRect, _pal.Text,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.SingleLine);
                }
            };
            _grip.MouseDown += delegate (object sender, MouseEventArgs e)
            {
                if (_flyout || e.Button != MouseButtons.Left) return;
                Rectangle pr = _pin.Bounds;   // 图钉区域始终可点，不依赖它是否可见
                if (e.X >= pr.Left && e.X < pr.Right && e.Y >= pr.Top && e.Y < pr.Bottom)
                {
                    TogglePin();
                    return;
                }
                int now = Environment.TickCount;
                bool doubleClick = _headerLastClickAt != 0 &&
                    now - _headerLastClickAt <= SystemInformation.DoubleClickTime &&
                    Math.Abs(e.X - _headerLastClickPoint.X) <= SystemInformation.DoubleClickSize.Width &&
                    Math.Abs(e.Y - _headerLastClickPoint.Y) <= SystemInformation.DoubleClickSize.Height;
                if (doubleClick)
                {
                    _headerLastClickAt = 0;
                    _headerDragPending = false;
                    ToggleLayout();
                    return;
                }
                _headerLastClickAt = now;
                _headerLastClickPoint = e.Location;
                _headerDragPending = e.X < _pin.Left - S(2);
                _headerDragStart = e.Location;
            };
            _grip.MouseMove += delegate (object sender, MouseEventArgs e)
            {
                if (!_headerDragPending || e.Button != MouseButtons.Left) return;
                int distance = Math.Abs(e.X - _headerDragStart.X) +
                    Math.Abs(e.Y - _headerDragStart.Y);
                if (distance < Math.Max(4, S(6))) return;
                _headerDragPending = false;
                ReleaseCapture();
                // 移动超过阈值后才交给 Windows，保留普通双击事件
                SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            };
            _grip.MouseUp += delegate { _headerDragPending = false; };
            Controls.Add(_grip);

            _pin = new Label();
            _pin.Text = "";
            _pin.Size = new Size(S(22), S(22));
            _pin.Location = new Point(_grip.ClientSize.Width - _pin.Width - S(4), (_grip.ClientSize.Height - _pin.Height) / 2);
            _pin.Cursor = Cursors.Hand;
            _pin.Visible = true;
            _pin.Paint += delegate (object sender, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float w = _pin.ClientSize.Width, h = _pin.ClientSize.Height;
                g.TranslateTransform(w / 2, h / 2);
                if (PanelPinned) g.RotateTransform(-45f);
                float size = Math.Min(w, h) - S(6);
                g.TranslateTransform(-size / 2, -size / 2);
                g.ScaleTransform(size / 24f, size / 24f);
                Color pinColor = PanelPinned ? _pal.Accent : _pal.Dim;
                using (Pen p = new Pen(pinColor, Math.Max(1.5f, 1.5f * _s) * 24f / size))
                using (GraphicsPath pinPath = new GraphicsPath())
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    PointF[] points = new PointF[] {
                        new PointF(16, 9), new PointF(17, 4), new PointF(18, 3),
                        new PointF(18, 2), new PointF(6, 2), new PointF(6, 3),
                        new PointF(7, 4), new PointF(8, 9), new PointF(6, 11),
                        new PointF(6, 13), new PointF(11, 13), new PointF(11, 20),
                        new PointF(12, 21), new PointF(13, 20), new PointF(13, 13),
                        new PointF(18, 13), new PointF(18, 11), new PointF(16, 9)
                    };
                    pinPath.AddPolygon(points);
                    g.DrawPath(p, pinPath);
                    g.DrawLine(p, 11, 4, 12, 10);
                }
                g.ResetTransform();
            };
            _pin.MouseClick += delegate (object sender, MouseEventArgs e)
            {
                TogglePin();
            };
            _grip.Controls.Add(_pin);
            _minimizeButton = MakeHeaderButton(false);
            _minimizeButton.MouseClick += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) MinimizeToTray();
            };
            _closeButton = MakeHeaderButton(true);
            _closeButton.MouseClick += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) RequestClose();
            };
            _grip.Controls.Add(_minimizeButton);
            _grip.Controls.Add(_closeButton);
            if (_flyout)
            {
                _pin.Visible = false;
                _minimizeButton.Visible = false;
                _closeButton.Visible = false;
            }
            LayoutHeaderButtons();
            _grip.Resize += delegate { LayoutHeaderButtons(); };

            if (_standalone || IsPrimary)
            {
                _tray = new NotifyIcon();
                _tray.Icon = LoadAppIcon();
                _tray.Text = "EdgePeek";
                _tray.Visible = true;
                _tray.ContextMenuStrip = BuildTrayMenu();
                _tray.MouseClick += delegate (object sender, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        if (_app != null) _app.ShowAll();
                        else RestoreFromTray();
                    }
                };
            }

            if (_standalone)
            {
                _desktopWatch = new Timer();
                _desktopWatch.Interval = 150;
                _desktopWatch.Tick += delegate { UpdateDesktopVisibility(); };
                _desktopWatch.Start();
            }

            _pathTip = new ToolTip();
            _pathTip.ShowAlways = true;
            _pathTip.UseFading = false;
            _pathTip.UseAnimation = false;
            _pathTip.InitialDelay = 400;
            _pathTip.ReshowDelay = 50;
            _pathTip.AutoPopDelay = 15000;
            if (_pal.TipBack != Color.Empty)
            {
                _pathTip.BackColor = _pal.TipBack;
                _pathTip.ForeColor = _pal.TipFore;
            }

            _menu = _flyout ? null : BuildFormMenu();
            ContextMenuStrip = _menu;

            // 所有格子共用一个右键菜单：旧实现每个格子都新建 ContextMenuStrip 并克隆全部分组子项，
            // 1000 个图标会产生数万控件，重建一次要数秒。共享菜单在每次弹出时按当前格子动态填充。
            _sharedCellMenu = new ContextMenuStrip();
            _sharedCellMenu.Font = MenuFont();
            _sharedCellMenu.Opening += OnSharedCellMenuOpening;
            _sharedCellMenu.Closed += delegate
            {
                if (ReferenceEquals(_lastCellMenu, _sharedCellMenu)) _lastCellMenu = null;
                _contextCell = null;
            };

            // 自绘边缘/角落缩放手柄（无边框窗体的系统非客户区缩放在圆角 Region 下不可靠）
            // 只保留右下角缩放（用户要求）
            if (!_flyout)
            {
                AddHandle("BR", Cursors.SizeNWSE);
                ApplyHandles();
            }

            // AllowDrop + 事件缺一不可：只有 AllowDrop=true 才向 OLE 注册拖放目标
            AttachDrop(this);
            AttachDrop(_host);
            AttachDrop(_grip);

            Rebuild();
            Position();
            AutoGrow();
            ApplyRegion();
            if (!_flyout) ApplyAuto();

            Resize += delegate
            {
                ApplyRegion();
                ApplyHandles();
                if (!_flyout && !_resizing && !_rebuilding && !_autoGrowing && !_handlingDpiChange &&
                    !_suppressStartupLayout) UpdateFlow();
            };
            ResizeEnd += delegate
            {
                if (_flyout) return;
                StorePanelBounds();
                Save();
            };
        }

        internal int S(int px) { return (int)Math.Round(px * _s); }
        int CellWidth() { return S(88); }
        int CellHeight() { return S(54); }
        int CellMargin() { return S(2); }
        int ContentPadding() { return S(8); }
        int MinimumWidth() { return S(120); }

        static int ClampOpacity(int value)
        {
            return Math.Max(65, Math.Min(100, value));
        }

        void SetOpacity(int value)
        {
            _cfg.opacity = ClampOpacity(value);
            Opacity = _cfg.opacity / 100.0;
            Save();
            if (_app != null) _app.ApplyOpacity();
        }

        Label MakeHeaderButton(bool close)
        {
            Label b = new Label();
            b.Text = "";
            b.Size = new Size(S(22), S(22));
            b.Cursor = Cursors.Hand;
            b.BackColor = Color.Transparent;
            bool hover = false;
            b.MouseEnter += delegate { hover = true; b.Invalidate(); };
            b.MouseLeave += delegate { hover = false; b.Invalidate(); };
            b.Paint += delegate (object sender, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (hover)
                {
                    Color hoverColor = close ? Color.FromArgb(196, 43, 28) : _pal.Hover;
                    using (GraphicsPath rp = RoundPath(new Rectangle(0, 0, b.Width, b.Height), S(8)))
                    using (SolidBrush br = new SolidBrush(hoverColor))
                        g.FillPath(br, rp);
                }
                Color c = hover ? (close ? Color.White : _pal.Text) : _pal.Dim;
                DrawControlGlyph(g, b.Width, b.Height, close, c);
            };
            return b;
        }

        void DrawControlGlyph(Graphics g, int width, int height, bool close, Color color)
        {
            float cx = width / 2f, cy = height / 2f;
            using (Pen p = new Pen(color, Math.Max(1.25f, 1.25f * _s)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (close)
                {
                    g.DrawLine(p, cx - S(4), cy - S(4), cx + S(4), cy + S(4));
                    g.DrawLine(p, cx + S(4), cy - S(4), cx - S(4), cy + S(4));
                }
                else g.DrawLine(p, cx - S(4), cy, cx + S(4), cy);
            }
        }

        static void DrawBrandIcon(Graphics g, Rectangle r)
        {
            if (r.Width < 4 || r.Height < 4) return;
            float scale = Math.Min(r.Width, r.Height) / 64f;
            GraphicsState state = g.Save();
            g.TranslateTransform(r.Left, r.Top);
            g.ScaleTransform(scale, scale);
            using (GraphicsPath outer = RoundPath(new Rectangle(2, 2, 60, 60), 16))
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Point(2, 2), new Point(62, 62),
                Color.FromArgb(102, 119, 237), Color.FromArgb(62, 79, 189)))
                g.FillPath(bg, outer);

            using (Pen highlight = new Pen(Color.FromArgb(97, 170, 181, 255), 1.5f))
            {
                highlight.StartCap = LineCap.Round;
                highlight.EndCap = LineCap.Round;
                g.DrawBezier(highlight, new PointF(8, 22), new PointF(8, 12),
                    new PointF(13, 8), new PointF(23, 8));
                g.DrawLine(highlight, 23, 8, 40, 8);
            }
            using (GraphicsPath back = RoundPath(new Rectangle(19, 12, 29, 30), 8))
            using (SolidBrush br = new SolidBrush(Color.FromArgb(133, 217, 222, 255)))
                g.FillPath(br, back);
            using (GraphicsPath front = RoundPath(new Rectangle(12, 20, 31, 31), 8))
            using (SolidBrush br = new SolidBrush(Color.FromArgb(247, 248, 255)))
                g.FillPath(br, front);
            using (GraphicsPath inner = RoundPath(new Rectangle(19, 27, 17, 17), 5))
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Point(19, 27), new Point(36, 44),
                Color.FromArgb(113, 130, 244), Color.FromArgb(78, 96, 215)))
                g.FillPath(bg, inner);
            using (SolidBrush br = new SolidBrush(Color.FromArgb(247, 248, 255)))
                g.FillEllipse(br, 24.3f, 32.3f, 6.4f, 6.4f);
            g.Restore(state);
        }

        void LayoutHeaderButtons()
        {
            int top = (_grip.ClientSize.Height - _closeButton.Height) / 2;
            _closeButton.Left = _grip.ClientSize.Width - S(4) - _closeButton.Width;
            _closeButton.Top = top;
            _minimizeButton.Left = _closeButton.Left - S(1) - _minimizeButton.Width;
            _minimizeButton.Top = top;
            _pin.Left = _minimizeButton.Left - S(2) - _pin.Width;
            _pin.Top = (_grip.ClientSize.Height - _pin.Height) / 2;
            _grip.Invalidate();
        }

        internal void ShowFromHotkey()
        {
            if (IsDisposed) return;
            if (!Visible)
            {
                RestoreFromTray();
                return;
            }
            WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
            UpdateDesktopVisibility();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_f10HotkeyOwner)
                RegisterHotKey(Handle, HOTKEY_F10, 0, VK_F10); // F10 被其他程序占用时注册失败，忽略即可
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_f10HotkeyOwner && IsHandleCreated) UnregisterHotKey(Handle, HOTKEY_F10);
            base.OnHandleDestroyed(e);
        }

        void MinimizeToTray()
        {
            if (_tray != null) _tray.Visible = true;
            ApplyDesktopTopMost(false);
            Hide();
        }

        internal void RestoreFromTray()
        {
            ShowInTaskbar = false;
            _activateOnShow = true;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            UpdateDesktopVisibility();
        }

        static bool IsDesktopWindowClass(string name)
        {
            return name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd";
        }

        void UpdateDesktopVisibility()
        {
            if (IsDisposed || Disposing || !Visible || _dragRemovalConfirming) return;
            ApplyDesktopTopMost(IsDesktopForeground());
        }

        internal void ApplyDesktopTopMost(bool desktop)
        {
            if (_flyout)
            {
                if (!TopMost) TopMost = true;
                return;
            }
            if (_desktopTopMost == desktop && TopMost == (PanelPinned || desktop)) return;
            bool changed = _desktopTopMost != desktop;
            _desktopTopMost = desktop;
            TopMost = PanelPinned || desktop;
            if (desktop && changed && IsHandleCreated)
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        void RequestRemove(int index)
        {
            StopRemoveAnimation();
            if (index < 0 || index >= _cfg.items.Count) return;
            _cfg.items.RemoveAt(index);
            List<string> gone = NormalizeGroups();
            Save();
            RefreshForms();
            CloseDissolvedGroups(gone);
        }

        void ConfirmDraggedRemoval(string path)
        {
            ConfirmDraggedRemoval(path, -1, DialogResult.None);
        }

        void ConfirmDraggedRemoval(string path, int sourceIndex)
        {
            ConfirmDraggedRemoval(path, sourceIndex, DialogResult.None);
        }

        void ConfirmDraggedRemoval(string path, int sourceIndex, DialogResult answer)
        {
            int index = ResolveDraggedIndex(path, sourceIndex);
            if (index < 0) return;
            if (answer == DialogResult.None)
            {
                if (_dragRemovalConfirming) return;
                _dragRemovalConfirming = true;
                try { answer = ShowDragRemovalConfirmation(); }
                finally { _dragRemovalConfirming = false; }
            }
            if (answer == DialogResult.Yes) AnimateRemove(index);
        }

        DialogResult ShowDragRemovalConfirmation()
        {
            bool wasTopMost = TopMost;
            try
            {
                TopMost = false;
                MSGBOXPARAMS parameters = new MSGBOXPARAMS();
                parameters.cbSize = (uint)Marshal.SizeOf(typeof(MSGBOXPARAMS));
                parameters.hwndOwner = Handle;
                parameters.lpszText = L.T("DragOutRemoveConfirm");
                parameters.lpszCaption = "EdgePeek";
                parameters.dwStyle = MB_YESNO | MB_ICONQUESTION | MB_DEFBUTTON2 |
                    MB_SETFOREGROUND | MB_SETTOPMOST;
                return (DialogResult)MessageBoxIndirect(parameters);
            }
            finally { TopMost = wasTopMost; }
        }

        void AnimateRemove(int index)
        {
            if (index < 0 || index >= _cfg.items.Count) return;
            StopRemoveAnimation();
            Control cell = null;
            foreach (Control c in _host.Controls)
                if (c.Tag is int && (int)c.Tag == index) { cell = c; break; }
            if (cell == null) { RequestRemove(index); return; }
            if (cell.Controls.Count > 0) cell.Controls[0].Visible = false;
            _removingCell = cell;
            _removePath = _cfg.items[index].p;
            _removeIndex = index;
            _removeProgress = 0f;
            _removeStarted = Environment.TickCount;
            _removeTimer = new Timer();
            _removeTimer.Interval = 16;
            _removeTimer.Tick += delegate
            {
                if (_removingCell == null || _removingCell.IsDisposed)
                {
                    StopRemoveAnimation();
                    return;
                }
                float move = Math.Max(0f, Math.Min(1f,
                    (Environment.TickCount - _removeStarted) / 170f));
                _removeProgress = 1f - (1f - move) * (1f - move) * (1f - move);
                _removingCell.Invalidate();
                if (move >= 1f) CommitAnimatedRemove();
            };
            _removeTimer.Start();
        }

        void CommitAnimatedRemove()
        {
            string path = _removePath;
            StopRemoveAnimation();
            int index = ResolveDraggedIndex(path, _removeIndex);
            if (index >= 0) RequestRemove(index);
        }

        void StopRemoveAnimation()
        {
            if (_removeTimer != null)
            {
                _removeTimer.Stop();
                _removeTimer.Dispose();
                _removeTimer = null;
            }
            if (_removingCell != null && !_removingCell.IsDisposed) _removingCell.Invalidate();
            _removingCell = null;
            _removePath = null;
            _removeIndex = -1;
            _removeProgress = 0f;
            _removeStarted = 0;
        }

        void RequestClose()
        {
            if (_flyout)
            {
                CloseGroupFlyout();
                return;
            }
            if (_app != null)
            {
                if (!IsPrimary)
                {
                    if (MessageBox.Show(this, L.T("ClosePanelConfirm"), "EdgePeek",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        _exitConfirmed = true;
                        Close();
                    }
                    return;
                }
                _app.Shutdown();
                return;
            }
            if (MessageBox.Show(this, L.T("CloseConfirm"), "EdgePeek",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _exitConfirmed = true;
                if (_tray != null) _tray.Visible = false;
                Close();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !_exitConfirmed)
            {
                e.Cancel = true;
                RequestClose();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!_flyout || IsDisposed) return;
            if (_flyoutDismissTimer == null)
            {
                _flyoutDismissTimer = new Timer();
                _flyoutDismissTimer.Interval = 140;
                _flyoutDismissTimer.Tick += delegate
                {
                    if (IsDisposed) return;
                    _flyoutDismissTimer.Stop();
                    if (!KeepGroupFlyoutAlive()) CloseGroupFlyout();
                };
            }
            _flyoutDismissTimer.Stop();
            _flyoutDismissTimer.Start();
        }

        bool KeepGroupFlyoutAlive()
        {
            if (_cellDragActive || _dragRemovalConfirming || _dragRemovalConfirmationPending) return true;
            IntPtr foreground = GetForegroundWindow();
            if (foreground == Handle) return true;
            if (_lastCellMenu != null && !_lastCellMenu.IsDisposed && _lastCellMenu.Visible &&
                foreground == _lastCellMenu.Handle) return true;
            for (int i = 0; i < _host.Controls.Count; i++)
            {
                ContextMenuStrip menu = _host.Controls[i].ContextMenuStrip;
                if (menu != null && menu.Visible && foreground == menu.Handle) return true;
            }
            if (ContextMenuStrip != null && ContextMenuStrip.Visible &&
                foreground == ContextMenuStrip.Handle) return true;
            StringBuilder name = new StringBuilder(32);
            GetClassName(foreground, name, name.Capacity);
            return name.ToString() == "#32770";
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_flyout && e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CloseGroupFlyout();
            }
        }

        // FlowLayoutPanel / Panel 的 DoubleBuffered 是 protected，反射开启以减少重绘闪烁
        static readonly PropertyInfo DoubleBufferedProperty = typeof(Control).GetProperty(
            "DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);

        static void EnableDoubleBuffer(Control c)
        {
            if (DoubleBufferedProperty != null) DoubleBufferedProperty.SetValue(c, true, null);
        }

        // ---------- 主题 ----------

        void LoadTheme()
        {
            _pal = new Palette();
            bool oceanDark = _cfg.theme == "ocean-dark";
            bool oceanLight = _cfg.theme == "ocean-light";
            bool light = _cfg.theme == "light-gray";
            _pal.Top = light ? Color.FromArgb(246, 246, 246) :
                oceanDark ? Color.FromArgb(18, 49, 54) :
                oceanLight ? Color.FromArgb(222, 240, 236) : Color.FromArgb(43, 43, 43);
            _pal.Bottom = light ? Color.FromArgb(255, 255, 255) :
                oceanDark ? Color.FromArgb(15, 43, 49) :
                oceanLight ? _pal.Top : Color.FromArgb(37, 37, 37);
            _pal.Header = _pal.Bottom;
            _pal.Cell = light ? _pal.Bottom : Color.FromArgb(37, 37, 37);
            if (oceanDark) _pal.Cell = Color.FromArgb(27, 59, 66);
            if (oceanLight) _pal.Cell = Color.FromArgb(255, 255, 255);
            _pal.Hover = light ? Color.FromArgb(240, 240, 240) :
                oceanDark ? Color.FromArgb(46, 86, 91) :
                oceanLight ? Color.FromArgb(21, 87, 94) : Color.FromArgb(58, 58, 58);
            _pal.Text = light ? Color.FromArgb(32, 32, 32) :
                oceanDark ? Color.FromArgb(220, 245, 241) :
                oceanLight ? Color.FromArgb(18, 56, 64) : Color.FromArgb(244, 244, 244);
            _pal.Dim = light ? Color.FromArgb(102, 102, 102) :
                oceanDark ? Color.FromArgb(140, 176, 175) :
                oceanLight ? Color.FromArgb(65, 100, 108) : Color.FromArgb(178, 178, 178);
            _pal.Border = light ? Color.FromArgb(216, 216, 216) :
                oceanDark ? Color.FromArgb(49, 81, 89) :
                oceanLight ? Color.FromArgb(185, 220, 214) : Color.FromArgb(72, 72, 72);
            _pal.Accent = light ? Color.FromArgb(70, 70, 70) :
                oceanDark ? Color.FromArgb(127, 216, 206) :
                oceanLight ? Color.FromArgb(44, 143, 133) : Color.FromArgb(190, 190, 190);
            _pal.HoverText = oceanLight ? Color.FromArgb(223, 245, 241) : _pal.Text;
            _pal.HoverLine = oceanDark ? Color.FromArgb(95, 204, 194) : Color.Empty;
            _pal.TipBack = oceanDark ? Color.FromArgb(8, 28, 32) :
                oceanLight ? Color.FromArgb(18, 56, 64) : Color.Empty;
            _pal.TipFore = oceanDark ? Color.FromArgb(207, 236, 232) :
                oceanLight ? Color.FromArgb(227, 244, 240) : Color.Empty;
            _pal.BadgeText = oceanDark ? Color.FromArgb(12, 43, 48) : Color.White;
            _pal.ImageBack = oceanDark || oceanLight;
            if (_pathTip != null && _pal.TipBack != Color.Empty)
            {
                _pathTip.BackColor = _pal.TipBack;
                _pathTip.ForeColor = _pal.TipFore;
            }
            else if (_pathTip != null)
            {
                _pathTip.BackColor = SystemColors.Info;
                _pathTip.ForeColor = SystemColors.InfoText;
            }
            ApplyPalette();
        }

        void SetTheme(string theme)
        {
            _cfg.theme = theme == "light-gray" || theme == "ocean-dark" || theme == "ocean-light"
                ? theme : "dark-gray";
            Save();
            if (_app != null) _app.RefreshSharedSettings();
            else { LoadTheme(); Rebuild(); }
        }

        void ApplyPalette()
        {
            BackColor = _pal.Top;
            if (_grip != null)
            {
                _grip.BackColor = _pal.ImageBack ? Color.Transparent : (_flyout ? _pal.Bottom : _pal.Header);
                _grip.Invalidate();
            }
            if (_pin != null) _pin.Invalidate();
            if (_minimizeButton != null) _minimizeButton.Invalidate();
            if (_closeButton != null) _closeButton.Invalidate();
            if (_host != null)
            {
                _host.BackColor = _pal.ImageBack ? Color.Transparent : _pal.Bottom;
                foreach (Control c in _host.Controls)
                    if (c is Panel && (c.Tag is int || c.Tag is string)) c.Invalidate();
                _host.Invalidate(true);
            }
            Invalidate(true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle &= ~WS_EX_APPWINDOW;
                cp.ExStyle |= WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _suppressStartupLayout = true;
            try
            {
                if (_hasStartupBounds)
                {
                    Point center = new Point(_startupBounds.X + _startupBounds.Width / 2,
                        _startupBounds.Y + _startupBounds.Height / 2);
                    Bounds = ClampToWorkingArea(_startupBounds, Screen.FromPoint(center).WorkingArea);
                    PanelCX = Left; PanelCY = Top; PanelW = Width; PanelH = Height;
                }
                int dpi = 0;
                try
                {
                    dpi = (int)GetDpiForWindow(Handle);
                    IntPtr monitor = MonitorFromWindow(Handle, 2);
                    int monitorDpiX, monitorDpiY;
                    int monitorHr = GetDpiForMonitor(monitor, 0, out monitorDpiX, out monitorDpiY);
                    if (monitorHr == 0 && monitorDpiX > 0) dpi = monitorDpiX;
                }
                catch { }
                if (dpi > 0) HandleDpiChanged(dpi, Bounds);
                if (_hasStartupBounds && Bounds != _startupBounds)
                {
                    StorePanelBounds();
                    Save();
                }
            }
            finally
            {
                _suppressStartupLayout = false;
                _shown = true;
            }
            int preference = DWMWCP_ROUND;
            if (DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE,
                ref preference, sizeof(int)) == 0)
            {
                _dwmRounded = true;
                if (Region != null)
                {
                    Region.Dispose();
                    Region = null;
                }
            }
            if (_activateOnShow)
            {
                _activateOnShow = false;
                BringToFront();
                Activate();
            }
        }

        static Bitmap _oceanBg;
        readonly Dictionary<string, Bitmap> _oceanBackCache = new Dictionary<string, Bitmap>();
        readonly List<string> _oceanBackOrder = new List<string>();

        static Bitmap OceanBg()
        {
            if (_oceanBg != null) return _oceanBg;
            try
            {
                using (Stream s = typeof(PeekForm).Assembly.GetManifestResourceStream("EdgePeek.assets.ocean-bg.jpg"))
                {
                    if (s != null) _oceanBg = new Bitmap(s);
                }
            }
            catch { }
            return _oceanBg;
        }

        Bitmap OceanBackdrop(int width, int height)
        {
            if (width < 2 || height < 2) return null;
            Bitmap img = OceanBg();
            if (img == null) return null;
            string key = _cfg.theme + "|" + width + "x" + height;
            Bitmap cached;
            if (_oceanBackCache.TryGetValue(key, out cached)) return cached;
            Bitmap bmp = null;
            try
            {
                bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
                using (Graphics bg = Graphics.FromImage(bmp))
                {
                    float scale = Math.Max(width / (float)img.Width, height / (float)img.Height);
                    int w = (int)Math.Ceiling(img.Width * scale);
                    int h = (int)Math.Ceiling(img.Height * scale);
                    bg.DrawImage(img, new Rectangle((width - w) / 2, (height - h) / 2, w, h));
                    Color tint = _cfg.theme == "ocean-light"
                        ? Color.FromArgb(196, 222, 240, 236)
                        : Color.FromArgb(120, 8, 28, 32);
                    using (SolidBrush t = new SolidBrush(tint))
                        bg.FillRectangle(t, 0, 0, width, height);
                }
                _oceanBackCache[key] = bmp;
                _oceanBackOrder.Add(key);
                while (_oceanBackOrder.Count > 4)
                {
                    string oldest = _oceanBackOrder[0];
                    _oceanBackOrder.RemoveAt(0);
                    Bitmap old;
                    if (_oceanBackCache.TryGetValue(oldest, out old))
                    {
                        _oceanBackCache.Remove(oldest);
                        if (old != null) old.Dispose();
                    }
                }
                return bmp;
            }
            catch
            {
                if (bmp != null) bmp.Dispose();
                return null;
            }
        }

        void ClearOceanBackdrop()
        {
            foreach (KeyValuePair<string, Bitmap> kv in _oceanBackCache)
                if (kv.Value != null) kv.Value.Dispose();
            _oceanBackCache.Clear();
            _oceanBackOrder.Clear();
        }

        bool DrawOceanBack(Graphics g, Rectangle rc)
        {
            if (!_pal.ImageBack || rc.Width < 2 || rc.Height < 2) return false;
            Bitmap backdrop = OceanBackdrop(rc.Width, rc.Height);
            if (backdrop == null) return false;
            g.DrawImageUnscaled(backdrop, rc.Location);
            return true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!DrawOceanBack(e.Graphics, ClientRectangle))
                base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!_pal.ImageBack)
            {
                using (SolidBrush b = new SolidBrush(_pal.Top))
                    e.Graphics.FillRectangle(b, ClientRectangle);
            }
            base.OnPaint(e);
        }

        void PaintBody(Graphics g, Rectangle rc)
        {
            if (rc.Width < 2 || rc.Height < 2) return;
            if (DrawOceanBack(g, rc)) return;
            using (SolidBrush b = new SolidBrush(_pal.Bottom))
                g.FillRectangle(b, rc);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _desktopWatch != null)
            {
                _desktopWatch.Stop();
                _desktopWatch.Dispose();
                _desktopWatch = null;
            }
            if (disposing && _pathTip != null)
            {
                _pathTip.Dispose();
                _pathTip = null;
            }
            if (disposing && _dragLineTimer != null)
            {
                _dragLineTimer.Stop();
                _dragLineTimer.Dispose();
                _dragLineTimer = null;
            }
            if (disposing && _groupDwellTimer != null)
            {
                _groupDwellTimer.Stop();
                _groupDwellTimer.Dispose();
                _groupDwellTimer = null;
            }
            if (disposing && _cellClickReleaseTimer != null)
            {
                _cellClickReleaseTimer.Stop();
                _cellClickReleaseTimer.Dispose();
                _cellClickReleaseTimer = null;
            }
            if (disposing && _flyoutDismissTimer != null)
            {
                _flyoutDismissTimer.Stop();
                _flyoutDismissTimer.Dispose();
                _flyoutDismissTimer = null;
            }
            if (disposing) StopRemoveAnimation();
            if (disposing && _dragLine != null)
            {
                _dragLine.Dispose();
                _dragLine = null;
            }
            if (disposing)
            {
                CancelGroupMenu();
                ClearScaledIcons();
                ClearCellPaths();
                ClearOceanBackdrop();
                if (_cellFont != null) _cellFont.Dispose();
                if (_badgeFont != null) _badgeFont.Dispose();
                if (_menuFont != null) _menuFont.Dispose();
                if (_cellFormat != null) _cellFormat.Dispose();
                if (_badgeFormat != null) _badgeFormat.Dispose();
                if (_sharedCellMenu != null)
                {
                    if (ReferenceEquals(_lastCellMenu, _sharedCellMenu)) _lastCellMenu = null;
                    _sharedCellMenu.Dispose();
                    _sharedCellMenu = null;
                }
                if (_lastCellMenu != null) _lastCellMenu.Dispose();
                if (_menu != null) _menu.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && _f10HotkeyOwner && m.WParam.ToInt32() == HOTKEY_F10 && !IsDisposed)
            {
                ShowFromHotkey();
                return;
            }
            if (m.Msg == WM_DPICHANGED && !IsDisposed)
            {
                if (!_shown)
                {
                    m.Result = IntPtr.Zero;
                    return;
                }
                int dpi = (int)(m.WParam.ToInt64() & 0xFFFFL);
                NativeRect suggested = (NativeRect)Marshal.PtrToStructure(m.LParam, typeof(NativeRect));
                HandleDpiChanged(dpi, suggested.ToRectangle());
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_SYSCOMMAND && (m.WParam.ToInt64() & 0xFFF0L) == SC_MINIMIZE)
                return;
            base.WndProc(ref m);
            if (m.Msg == WM_SIZE && m.WParam.ToInt32() == SIZE_MINIMIZED && Visible)
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    if (Visible && WindowState == FormWindowState.Minimized)
                    {
                        WindowState = FormWindowState.Normal;
                        Show();
                        Activate();
                    }
                }));
            }
            if (m.Msg == WM_DISPLAYCHANGE && !IsDisposed)
            {
                BeginInvoke(new MethodInvoker(delegate { RecoverDisplayBounds(); }));
            }
            if (m.Msg == WM_EXITSIZEMOVE)
            {
                _pin.Visible = true;
                _pin.Invalidate();
                // 原生拖动/缩放结束后保存位置与尺寸
                StorePanelBounds();
                Save();
                UpdateMargins();
                _grip.Refresh();
            }
        }

        void HandleDpiChanged(int dpi, Rectangle suggested)
        {
            if (_handlingDpiChange || IsDisposed || dpi <= 0) return;
            float scale = dpi / 96f;
            if (Math.Abs(scale - _s) < 0.001f) return;
            _handlingDpiChange = true;
            try
            {
                StopRemoveAnimation();
                ClearDragLine();
                if (_dragLine != null)
                {
                    _dragLine.Dispose();
                    _dragLine = null;
                }
                _s = scale;
                _panel.dpi = dpi;
                if (IsPrimary) _cfg.dpi = dpi;
                if (_cellFont != null) { _cellFont.Dispose(); _cellFont = null; }
                if (_badgeFont != null) { _badgeFont.Dispose(); _badgeFont = null; }
                if (_menuFont != null) { _menuFont.Dispose(); _menuFont = null; }
                ClearScaledIcons();
                ClearCellPaths();
                if (_menu != null) _menu.Font = MenuFont();
                if (_sharedCellMenu != null) _sharedCellMenu.Font = MenuFont();
                if (!_flyout)
                {
                    if (_app != null) _app.CloseGroupFlyouts();
                    else if (_standaloneGroupFlyout != null && !_standaloneGroupFlyout.IsDisposed)
                        _standaloneGroupFlyout.CloseGroupFlyout();
                }
                if (suggested.Width > 0 && suggested.Height > 0)
                {
                    Point suggestedCenter = new Point(
                        suggested.X + suggested.Width / 2, suggested.Y + suggested.Height / 2);
                    Bounds = ClampToWorkingArea(suggested, Screen.FromPoint(suggestedCenter).WorkingArea);
                }
                ApplyDpiMetrics();
                PanelW = Width;
                PanelH = Height;
                Rebuild();
                ApplyHandles();
                ApplyRegion();
                if (!_flyout && !_suppressStartupLayout)
                {
                    StorePanelBounds();
                    Save();
                }
            }
            finally { _handlingDpiChange = false; }
        }

        void RecoverDisplayBounds()
        {
            if (IsDisposed || _handlingDpiChange || !IsHandleCreated || !_shown || _suppressStartupLayout) return;
            if (_flyout)
            {
                PositionGroupFlyout();
                return;
            }
            Rectangle before = Bounds;
            int oldCx = PanelCX, oldCy = PanelCY, oldW = PanelW, oldH = PanelH;
            Position();
            Bounds = ClampToWorkingArea(Bounds, Screen.FromControl(this).WorkingArea);
            UpdateMargins();
            _host.PerformLayout();
            int bottom = 0;
            foreach (Control child in _host.Controls)
                bottom = Math.Max(bottom, child.Bottom + child.Margin.Bottom);
            int neededHeight = _grip.Height + _host.Padding.Top + bottom + _host.Padding.Bottom;
            _host.AutoScroll = neededHeight > Height;
            if (Bounds != before || PanelCX != oldCx || PanelCY != oldCy || PanelW != oldW || PanelH != oldH)
            {
                StorePanelBounds();
                Save();
            }
        }

        void ApplyDpiMetrics()
        {
            _grip.Height = S(28);
            _pin.Size = new Size(S(22), S(22));
            _minimizeButton.Size = new Size(S(22), S(22));
            _closeButton.Size = new Size(S(22), S(22));
            _host.Padding = new Padding(S(8));
            LayoutHeaderButtons();
        }

        void TogglePin()
        {
            PanelPinned = !PanelPinned;
            TopMost = PanelPinned || _desktopTopMost;
            Save();
            _pin.Visible = true;
            _pin.Invalidate();
            if (PanelPinned) { BringToFront(); Activate(); }
        }

        // ---------- 自绘缩放手柄 ----------

        void AddHandle(string dir, Cursor cursor)
        {
            Panel p = new Panel();
            p.BackColor = Color.Transparent;
            p.Cursor = cursor;
            p.Tag = dir;
            p.MouseDown += RS_Down;
            p.MouseMove += RS_Move;
            p.MouseUp += RS_Up;
            AttachDrop(p);
            Controls.Add(p);
            p.BringToFront();   // WinForms 中先添加的控件 z-order 更靠前，必须置顶手柄
            _handles[dir] = p;
        }

        void ApplyHandles()
        {
            int d = Math.Max(S(6), 6);
            int W = ClientSize.Width, H = ClientSize.Height;
            Panel p;
            if (_handles.TryGetValue("T", out p)) p.Bounds = new Rectangle(0, 0, W, d);
            if (_handles.TryGetValue("B", out p)) p.Bounds = new Rectangle(0, H - d, W, d);
            if (_handles.TryGetValue("L", out p)) p.Bounds = new Rectangle(0, 0, d, H);
            if (_handles.TryGetValue("R", out p)) p.Bounds = new Rectangle(W - d, 0, d, H);
            if (_handles.TryGetValue("TL", out p)) p.Bounds = new Rectangle(0, 0, d, d);
            if (_handles.TryGetValue("TR", out p)) p.Bounds = new Rectangle(W - d, 0, d, d);
            if (_handles.TryGetValue("BL", out p)) p.Bounds = new Rectangle(0, H - d, d, d);
            if (_handles.TryGetValue("BR", out p))
            {
                int b = Math.Max(S(16), 16);
                p.Bounds = new Rectangle(W - b - S(2), H - b - S(2), b, b);  // 往内缩，避开圆角裁剪
            }
        }

        void RS_Down(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _resizeDir = (string)((Panel)sender).Tag;
            _resizing = true;               // 缩放期间禁止重建/重排，避免闪烁
            _rsStart = Cursor.Position;
            _rsBounds = Bounds;
            ((Panel)sender).Capture = true;
        }

        void RS_Move(object sender, MouseEventArgs e)
        {
            if (_resizeDir == null) return;
            int dx = Cursor.Position.X - _rsStart.X;
            int dy = Cursor.Position.Y - _rsStart.Y;
            Rectangle r = _rsBounds;
            if (_resizeDir.IndexOf('L') >= 0) { r.X += dx; r.Width -= dx; }
            if (_resizeDir.IndexOf('R') >= 0) { r.Width += dx; }
            if (_resizeDir.IndexOf('T') >= 0) { r.Y += dy; r.Height -= dy; }
            if (_resizeDir.IndexOf('B') >= 0) { r.Height += dy; }
            int minW = MinimumWidth();
            int minH = _grip.Height + CellHeight() + ContentPadding() * 2;
            if (r.Width < minW)
            {
                if (_resizeDir.IndexOf('L') >= 0) r.X -= (minW - r.Width);
                r.Width = minW;
            }
            if (r.Height < minH)
            {
                if (_resizeDir.IndexOf('T') >= 0) r.Y -= (minH - r.Height);
                r.Height = minH;
            }
            Bounds = r;
            ApplyRegion();   // 缩放中同步圆角，避免露出残缺背景
        }

        void RS_Up(object sender, MouseEventArgs e)
        {
            if (_resizeDir == null) return;
            _resizeDir = null;
            _resizing = false;
            ((Panel)sender).Capture = false;
            StorePanelBounds();
            Save();
            ApplyRegion();
            ApplyHandles();
            UpdateFlow();    // 松开鼠标后才做重排（必要时才 Rebuild）
            UpdateMargins();
            _grip.Refresh();
        }

        GraphicsPath CellPath(bool hover)
        {
            if (hover)
            {
                if (_cellHoverPath == null)
                    _cellHoverPath = RoundPath(new Rectangle(0, 0, CellWidth() - 1, CellHeight() - 1), S(8));
                return _cellHoverPath;
            }
            if (_cellPath == null)
                _cellPath = RoundPath(new Rectangle(0, 0, CellWidth(), CellHeight()), S(8));
            return _cellPath;
        }

        GraphicsPath BadgePath()
        {
            if (_badgePath == null)
                _badgePath = RoundPath(new Rectangle(0, 0, S(16), S(16)), S(5));
            return _badgePath;
        }

        void ClearCellPaths()
        {
            if (_cellPath != null) { _cellPath.Dispose(); _cellPath = null; }
            if (_cellHoverPath != null) { _cellHoverPath.Dispose(); _cellHoverPath = null; }
            if (_badgePath != null) { _badgePath.Dispose(); _badgePath = null; }
        }

        static GraphicsPath RoundPath(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            rad = Math.Max(1, Math.Min(rad, Math.Min(r.Width, r.Height) / 2));
            p.AddArc(r.X, r.Y, rad * 2, rad * 2, 180, 90);
            p.AddArc(r.Right - rad * 2, r.Y, rad * 2, rad * 2, 270, 90);
            p.AddArc(r.Right - rad * 2, r.Bottom - rad * 2, rad * 2, rad * 2, 0, 90);
            p.AddArc(r.X, r.Bottom - rad * 2, rad * 2, rad * 2, 90, 90);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath RoundPath(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            rad = Math.Max(1f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2f));
            p.AddArc(r.X, r.Y, rad * 2f, rad * 2f, 180, 90);
            p.AddArc(r.Right - rad * 2f, r.Y, rad * 2f, rad * 2f, 270, 90);
            p.AddArc(r.Right - rad * 2f, r.Bottom - rad * 2f, rad * 2f, rad * 2f, 0, 90);
            p.AddArc(r.X, r.Bottom - rad * 2f, rad * 2f, rad * 2f, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------- 配置 ----------

        bool ReadConfig(string json)
        {
            _legacyLayout = json.IndexOf("\"opacity\"", StringComparison.OrdinalIgnoreCase) < 0;
            _densityMigration = json.IndexOf("\"density\"", StringComparison.OrdinalIgnoreCase) < 0;
            using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                Config c = (Config)ConfigSerializer.ReadObject(ms);
                if (c == null) return false;
                if (c.items == null) c.items = new List<Entry>();
                if (c.groups == null) c.groups = new List<Group>();
                if (c.panels == null) c.panels = new List<PanelState>();
                if (string.IsNullOrEmpty(c.edge)) c.edge = "right";
                if (_legacyLayout) c.opacity = 98;
                if (_densityMigration || c.density < 5) { _densityMigration = true; c.density = 5; }
                if (c.language != "en-US" && c.language != "fr-FR" && c.language != "ru-RU") c.language = "zh-CN";
                c.theme = c.theme == "light-gray" || c.theme == "ocean-dark" || c.theme == "ocean-light"
                    ? c.theme : "dark-gray";
                c.opacity = ClampOpacity(c.opacity);
                if (c.cx == 0 && c.cy == 0) { c.cx = -1; c.cy = -1; }

                Dictionary<string, bool> groupIds = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < c.groups.Count; i++)
                {
                    Group group = c.groups[i];
                    if (group == null) { c.groups.RemoveAt(i--); continue; }
                    if (string.IsNullOrEmpty(group.id) || groupIds.ContainsKey(group.id))
                        group.id = Guid.NewGuid().ToString("N");
                    groupIds[group.id] = true;
                    if (string.IsNullOrWhiteSpace(group.name)) group.name = "Group " + (i + 1);
                }
                for (int i = 0; i < c.items.Count; i++)
                {
                    Entry entry = c.items[i];
                    if (entry == null) { c.items.RemoveAt(i--); continue; }
                    if (string.IsNullOrEmpty(entry.p)) { c.items.RemoveAt(i--); continue; }
                    if (!string.IsNullOrEmpty(entry.g) && !groupIds.ContainsKey(entry.g)) entry.g = null;
                }

                // 组内只剩一个图标（或已经空了）时在加载时自动取消该组，并移除它遗留的组面板
                List<string> dissolved = DissolveSmallGroups(c);
                if (dissolved != null)
                {
                    _groupsNormalized = true;
                    for (int i = 0; i < dissolved.Count; i++) groupIds.Remove(dissolved[i]);
                    for (int i = c.panels.Count - 1; i >= 0; i--)
                    {
                        PanelState stale = c.panels[i];
                        if (stale == null || string.IsNullOrEmpty(stale.groupId)) continue;
                        for (int j = 0; j < dissolved.Count; j++)
                            if (string.Equals(stale.groupId, dissolved[j], StringComparison.OrdinalIgnoreCase))
                            { c.panels.RemoveAt(i); break; }
                    }
                }

                if (c.panels.Count == 0)
                {
                    PanelState main = new PanelState();
                    main.id = "main";
                    main.edge = c.edge;
                    main.pinned = c.pinned;
                    main.cx = c.cx; main.cy = c.cy; main.w = c.w; main.h = c.h;
                    c.panels.Add(main);
                }
                PanelState primary = null;
                for (int i = 0; i < c.panels.Count; i++)
                {
                    PanelState panel = c.panels[i];
                    if (panel == null) { c.panels.RemoveAt(i--); continue; }
                    if (string.Equals(panel.id, "main", StringComparison.OrdinalIgnoreCase))
                    { primary = panel; break; }
                }
                if (primary == null && c.panels.Count > 0)
                {
                    primary = c.panels[0];
                    primary.id = "main";
                }
                if (primary != null)
                {
                    if (c.panels.IndexOf(primary) > 0)
                    {
                        c.panels.Remove(primary);
                        c.panels.Insert(0, primary);
                    }
                    primary.groupId = null;
                    if (string.IsNullOrEmpty(primary.edge)) primary.edge = "right";
                    if (primary.dpi <= 0) primary.dpi = c.dpi;
                    c.dpi = primary.dpi;
                    c.edge = primary.edge; c.pinned = primary.pinned;
                    c.cx = primary.cx; c.cy = primary.cy; c.w = primary.w; c.h = primary.h;
                }
                Dictionary<string, bool> panelIds = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < c.panels.Count; i++)
                {
                    PanelState panel = c.panels[i];
                    if (string.IsNullOrEmpty(panel.id) || panelIds.ContainsKey(panel.id))
                        panel.id = Guid.NewGuid().ToString("N");
                    panelIds[panel.id] = true;
                    if (panel.dpi <= 0) panel.dpi = c.dpi;
                    if (string.IsNullOrEmpty(panel.edge)) panel.edge = "right";
                    if (!string.IsNullOrEmpty(panel.groupId) && !groupIds.ContainsKey(panel.groupId))
                        panel.groupId = null;
                }
                _cfg = c;
                return true;
            }
        }

        void LoadConfig()
        {
            _cfg = new Config();
            _legacyLayout = false;
            _densityMigration = false;
            _groupsNormalized = false;
            bool loaded = false;
            try
            {
                if (File.Exists(_cfgPath))
                    loaded = ReadConfig(File.ReadAllText(_cfgPath, Encoding.UTF8));
            }
            catch (Exception ex) { LogError("LoadConfig", ex); }

            string backupPath = _cfgPath + ".bak";
            if (!loaded && File.Exists(backupPath))
            {
                try
                {
                    if (ReadConfig(File.ReadAllText(backupPath, Encoding.UTF8)))
                    {
                        if (File.Exists(_cfgPath))
                            File.Copy(_cfgPath, _cfgPath + ".corrupt", true);
                        string restorePath = _cfgPath + ".restore";
                        File.Copy(backupPath, restorePath, true);
                        if (File.Exists(_cfgPath)) File.Replace(restorePath, _cfgPath, null);
                        else File.Move(restorePath, _cfgPath);
                        LogInfo("LoadConfig restored from backup");
                        loaded = true;
                    }
                }
                catch (Exception ex) { LogError("RestoreConfig", ex); }
            }
            if (_cfg.groups == null) _cfg.groups = new List<Group>();
            if (_cfg.panels == null) _cfg.panels = new List<PanelState>();
            if (_cfg.panels.Count == 0)
            {
                PanelState main = new PanelState();
                main.edge = _cfg.edge; main.pinned = _cfg.pinned;
                main.cx = _cfg.cx; main.cy = _cfg.cy; main.w = _cfg.w; main.h = _cfg.h;
                _cfg.panels.Add(main);
            }
            L.SetLanguage(_cfg.language);
            // 加载时自动解散了分组：立即落盘，避免磁盘上继续留着已失效的分组和组面板
            if (_groupsNormalized)
            {
                _groupsNormalized = false;
                try { WriteConfig(); }
                catch (Exception ex) { LogError("SaveNormalizedGroups", ex); }
            }
        }

        void Save()
        {
            if (_app != null) _app.Save();
            else WriteConfig();
        }

        internal void WriteConfig()
        {
            try
            {
                for (int i = 0; i < _cfg.panels.Count; i++)
                {
                    PanelState panel = _cfg.panels[i];
                    if (panel == null || !string.Equals(panel.id, "main", StringComparison.OrdinalIgnoreCase)) continue;
                    panel.groupId = null;
                    panel.edge = _cfg.edge; panel.pinned = _cfg.pinned;
                    panel.cx = _cfg.cx; panel.cy = _cfg.cy; panel.w = _cfg.w; panel.h = _cfg.h;
                    panel.dpi = _cfg.dpi;
                    break;
                }
                if (!Directory.Exists(_dir)) Directory.CreateDirectory(_dir);
                string tempPath = _cfgPath + ".tmp";
                using (FileStream fs = File.Create(tempPath))
                {
                    ConfigSerializer.WriteObject(fs, _cfg);
                    fs.Flush(true);
                }
                if (File.Exists(_cfgPath))
                {
                    try { File.Copy(_cfgPath, _cfgPath + ".bak", true); }
                    catch (Exception ex) { LogError("SaveBackup", ex); }
                    if (!MoveFileEx(tempPath, _cfgPath, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
                        File.Replace(tempPath, _cfgPath, _cfgPath + ".bak");
                }
                else File.Move(tempPath, _cfgPath);
            }
            catch (Exception ex) { LogError("Save", ex); }
        }

        void ApplyAuto()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (k == null) return;
                    if (_cfg.auto) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch (Exception ex) { LogError("ApplyAuto", ex); }
        }

        // ---------- 布局 ----------

        int VisibleCount() { return VisibleSlots().Count; }

        int LayoutColumns()
        {
            int avail = _host.ClientSize.Width - _host.Padding.Left - _host.Padding.Right;
            int margin = CellMargin() * 2;
            return Math.Max(1, (avail + margin) / (CellWidth() + margin));
        }

        void UpdateFlow()
        {
            int columns = LayoutColumns();
            if (columns == _layoutColumns) return;
            _horizontal = columns > 1;
            Rebuild();
        }

        // 窄面板时把图标居中，避免缩放后右侧空出一大块
        void UpdateMargins()
        {
            int cw = CellWidth(), gap = CellMargin() * 2, pad = ContentPadding();
            int avail = _host.ClientSize.Width - 2 * pad;
            int cols = Math.Max(1, (avail + gap) / (cw + gap));
            int left = pad, right = pad;
            if (cols <= 1)
            {
                left = pad + Math.Max(0, (avail - cw - gap) / 2);
                right = left;
            }
            if (_host.Padding.Left != left || _host.Padding.Right != right)
                _host.Padding = new Padding(left, pad, right, pad);
        }

        Font CellFont()
        {
            if (_cellFont == null) _cellFont = new Font("Microsoft YaHei UI", 9.5f * _s);
            return _cellFont;
        }

        StringFormat CellFormat()
        {
            if (_cellFormat == null)
            {
                _cellFormat = new StringFormat();
                _cellFormat.Alignment = StringAlignment.Center;
                _cellFormat.LineAlignment = StringAlignment.Center;
                if (_flyout) _cellFormat.FormatFlags = StringFormatFlags.NoWrap;
                _cellFormat.Trimming = StringTrimming.EllipsisCharacter;
            }
            return _cellFormat;
        }

        Font BadgeFont()
        {
            if (_badgeFont == null) _badgeFont = new Font("Segoe UI", 7.5f * _s, FontStyle.Bold);
            return _badgeFont;
        }

        Font MenuFont()
        {
            // 菜单按系统原生字号显示：字体以磅为单位，ToolStrip 会按所在显示器 DPI
            // 自动渲染，不能再乘 _s，否则面板在 225% 显示器时菜单会放大到两倍以上。
            if (_menuFont == null) _menuFont = new Font("Microsoft YaHei UI", 9f);
            return _menuFont;
        }

        StringFormat BadgeFormat()
        {
            if (_badgeFormat == null)
            {
                _badgeFormat = new StringFormat();
                _badgeFormat.Alignment = StringAlignment.Center;
                _badgeFormat.LineAlignment = StringAlignment.Center;
            }
            return _badgeFormat;
        }

        internal void Rebuild()
        {
            if (_rebuilding) return;
            _rebuilding = true;
            try
            {
            CancelGroupMenu();
            StopRemoveAnimation();
            ClearDragLine();
            // 先挂起布局：WrapContents/FlowDirection 的赋值即使值未变也会触发整表重排。
            _host.SuspendLayout();
            _layoutColumns = LayoutColumns();
            _horizontal = _layoutColumns > 1;
            if (!_host.WrapContents) _host.WrapContents = true;
            if (_host.FlowDirection != FlowDirection.LeftToRight)
                _host.FlowDirection = FlowDirection.LeftToRight;

            int cw = CellWidth(), ch = CellHeight(), gap = CellMargin();
            bool reuseCells = _cellStates.Count > 0 && cw == _builtCellWidth &&
                ch == _builtCellHeight && Math.Abs(_s - _builtScale) < 0.0001f;
            // 只有新增、释放、排序或尺寸变化才需要真正跑一次布局；
            // 重命名、主题、设置刷新等纯内容更新可以完全跳过 FlowLayoutPanel 的 O(n) 布局。
            bool layoutDirty = !reuseCells;
            if (!reuseCells) TeardownCells();
            List<object> slots = VisibleSlots();
            int n = slots.Count;
            Dictionary<Entry, int> entryIndex = new Dictionary<Entry, int>();
            for (int i = 0; i < _cfg.items.Count; i++)
                if (!entryIndex.ContainsKey(_cfg.items[i])) entryIndex[_cfg.items[i]] = i;

            if (n == 0)
            {
                TeardownCells();
                Label h = new Label();
                h.Text = L.T("DropHere");
                h.ForeColor = _pal.Dim;
                h.TextAlign = ContentAlignment.MiddleCenter;
                h.Font = new Font("Microsoft YaHei UI", 10f * _s);
                h.AutoSize = false;
                h.Size = new Size(cw, S(76));
                AttachDrop(h);
                _host.Controls.Add(h);
                _host.ResumeLayout();
                UpdateMargins();
                AutoGrow(false);
                _builtCellWidth = cw;
                _builtCellHeight = ch;
                _builtScale = _s;
                return;
            }

            Dictionary<object, Panel> reusable = new Dictionary<object, Panel>();
            if (reuseCells)
            {
                foreach (KeyValuePair<Panel, CellState> kv in _cellStates)
                {
                    CellState st = kv.Value;
                    object k = st.group ? (object)st.groupId : st.entry;
                    if (k != null && !reusable.ContainsKey(k)) reusable[k] = kv.Key;
                }
            }

            List<Panel> ordered = new List<Panel>(n);
            HashSet<Panel> keep = new HashSet<Panel>();
            for (int i = 0; i < n; i++)
            {
                object slot = slots[i];
                Group group = slot as Group;
                Entry entry = slot as Entry;
                object key = group != null ? (object)group.id : entry;
                Panel cell = null;
                CellState state = null;
                bool isNew = false;
                if (reuseCells && key != null && reusable.TryGetValue(key, out cell))
                {
                    reusable.Remove(key);
                    state = _cellStates[cell];
                }
                else
                {
                    cell = new CellPanel();
                    EnableDoubleBuffer(cell);
                    cell.AllowDrop = true;
                    cell.Cursor = Cursors.Hand;
                    cell.Size = new Size(cw, ch);
                    cell.BackColor = Color.Transparent;
                    cell.Margin = new Padding(gap, gap, gap, gap);
                    AttachDrop(cell);
                    state = new CellState();
                    _cellStates[cell] = state;
                    if (group != null) BuildGroupCell(cell, state, cw, ch);
                    else BuildEntryCell(cell, state, cw, ch);
                    isNew = true;
                }
                // 分组格需要区分右键单击（菜单）和右键双击（一键运行组），
                // 因此不挂自动菜单，由 BuildGroupCell 的定时器在双击间隔后手动弹出。
                // 普通格也改为在 MouseUp 显式弹出共享菜单（见 BuildEntryCell），
                // 不再依赖自动 WM_CONTEXTMENU——后者在子控件/非前台等情况下会偶发不弹。
                CellPanel cellPanel = cell as CellPanel;
                if (cellPanel != null) cellPanel.SuppressContextMenu = true;
                cell.ContextMenuStrip = null;
                keep.Add(cell);
                bool changed = isNew;
                if (group != null)
                {
                    state.group = true;
                    state.groupId = group.id;
                    if (UpdateGroupState(state, group, cw, ch)) changed = true;
                    cell.Tag = group.id;
                }
                else
                {
                    state.group = false;
                    state.entry = entry;
                    int index;
                    if (!entryIndex.TryGetValue(entry, out index)) index = IndexOfEntry(entry);
                    if (state.index != index) changed = true;
                    state.index = index;
                    if (UpdateEntryState(state, entry, index)) changed = true;
                    cell.Tag = index;
                    UpdateCellTip(cell, state);
                }
                if (isNew) { _host.Controls.Add(cell); layoutDirty = true; }
                if (changed) cell.Invalidate();
                ordered.Add(cell);
            }

            // 只释放本次不再需要的格子（删除、移组或被分组折叠掉的条目）。
            foreach (KeyValuePair<object, Panel> kv in reusable)
            {
                Panel old = kv.Value;
                layoutDirty = true;
                _cellStates.Remove(old);
                ClearCellTip(old);
                old.ContextMenuStrip = null;
                old.Dispose();
            }
            for (int i = _host.Controls.Count - 1; i >= 0; i--)
            {
                Control c = _host.Controls[i];
                Panel p = c as Panel;
                if (p != null && keep.Contains(p)) continue;
                layoutDirty = true;
                if (p != null) _cellStates.Remove(p);
                ClearCellTip(c);
                c.ContextMenuStrip = null;
                c.Dispose();
            }

            // 复用控件保持原有顺序；有插入/排序时再调整 z-order，仍不创建新句柄。
            bool orderOk = _host.Controls.Count == ordered.Count;
            if (orderOk)
            {
                for (int i = 0; i < ordered.Count; i++)
                {
                    if (!ReferenceEquals(_host.Controls[i], ordered[i]))
                    {
                        orderOk = false;
                        break;
                    }
                }
            }
            if (!orderOk)
            {
                layoutDirty = true;
                for (int i = 0; i < ordered.Count; i++)
                    _host.Controls.SetChildIndex(ordered[i], i);
            }
            for (int i = 0; i < ordered.Count; i++)
            {
                Control badge = ordered[i].Controls.Count > 0 ? ordered[i].Controls[0] : null;
                if (badge != null && badge.Visible) badge.Visible = false;
            }
            if (_contextCell != null && _contextCell.IsDisposed) _contextCell = null;
            _host.ResumeLayout(layoutDirty);
            UpdateMargins();
            AutoGrow(false);
            _builtCellWidth = cw;
            _builtCellHeight = ch;
            _builtScale = _s;
            }
            finally { _rebuilding = false; }
        }

        void BuildEntryCell(Panel cell, CellState state, int cw, int ch)
        {
            bool cellHover = false;
            Label x = new Label();                  // Controls[0]：测试钩子依赖
            bool xHover = false;
            x.Text = "";
            x.TextAlign = ContentAlignment.MiddleCenter;
            x.ForeColor = Color.White;
            x.BackColor = Color.Transparent;
            x.Bounds = new Rectangle(cw - S(20), S(2), S(16), S(16));
            x.Cursor = Cursors.Hand;
            x.Paint += delegate (object sender, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (xHover)
                {
                    GraphicsPath rp = BadgePath();
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(196, 43, 28)))
                        g.FillPath(br, rp);
                }
                DrawControlGlyph(g, x.Width, x.Height, true,
                    xHover ? Color.White : _pal.Dim);
            };
            x.Visible = false;
            cell.Controls.Add(x);

            cell.Paint += delegate (object sender, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.Default;
                bool removing = cell == _removingCell;
                float fade = removing ? Math.Max(0f, 1f - _removeProgress) : 1f;
                int alpha = (int)Math.Round(255 * fade);
                Color cellColor = cellHover ? _pal.Hover : _pal.Cell;
                GraphicsPath rp = CellPath(false);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(alpha, cellColor)))
                    g.FillPath(br, rp);
                if (cellHover && _pal.HoverLine != Color.Empty && fade >= 0.999f)
                {
                    using (Pen hp = new Pen(_pal.HoverLine))
                        g.DrawPath(hp, CellPath(true));
                }
                Bitmap ic = state.icon;
                if (ic != null)
                {
                    int iconSize = S(30);
                    Rectangle iconBounds = new Rectangle((cw - iconSize) / 2,
                        S(3), iconSize, iconSize);
                    if (fade >= 0.999f) g.DrawImage(ic, iconBounds);
                    else
                    {
                        using (ImageAttributes attrs = new ImageAttributes())
                        {
                            ColorMatrix matrix = new ColorMatrix();
                            matrix.Matrix33 = fade;
                            attrs.SetColorMatrix(matrix);
                            g.DrawImage(ic, iconBounds, 0, 0, ic.Width, ic.Height,
                                GraphicsUnit.Pixel, attrs);
                        }
                    }
                }
                Rectangle rc = new Rectangle(S(1), ch - S(18), cw - S(2), S(16));
                Color labelColor = cellHover ? _pal.HoverText : _pal.Text;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(alpha, labelColor)))
                    g.DrawString(state.name == null ? "" : state.name, CellFont(), br, rc, CellFormat());
                if (removing)
                {
                    float flash = (float)Math.Sin(Math.PI * _removeProgress);
                    using (SolidBrush br = new SolidBrush(Color.FromArgb((int)(55 * flash), 196, 43, 28)))
                        g.FillPath(br, CellPath(false));
                }
            };

            cell.MouseEnter += delegate
            {
                cellHover = true;
                xHover = false;
                x.Visible = _cfg.showDeleteBadges;
                cell.Invalidate();
            };
            MethodInvoker clearHover = delegate
            {
                if (cell.IsDisposed) return;
                Point p = cell.PointToClient(Cursor.Position);
                if (!cell.ClientRectangle.Contains(p))
                {
                    cellHover = false;
                    xHover = false;
                    x.Visible = false;
                    cell.Invalidate();
                }
            };
            cell.MouseLeave += delegate { cell.BeginInvoke(clearHover); };
            cell.MouseDown += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right)
                {
                    _contextCell = cell;
                    cellHover = false;
                    xHover = false;
                    x.Visible = false;
                    cell.Invalidate();
                    return;
                }
                if (e.Button != MouseButtons.Left) return;
                _cellDragStart = e.Location;
                _cellDragIndex = state.index;
                _cellDragPath = state.path;
                if (_pathTip != null) _pathTip.Hide(cell);
            };
            cell.MouseMove += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || _cellDragActive || _cellDragIndex != state.index) return;
                int distance = Math.Abs(e.X - _cellDragStart.X) + Math.Abs(e.Y - _cellDragStart.Y);
                if (distance < Math.Max(4, S(6)) || string.IsNullOrEmpty(state.path)) return;
                DragCell(cell, state.path);
            };
            cell.QueryContinueDrag += OnCellQueryContinueDrag;
            cell.GiveFeedback += OnCellGiveFeedback;
            // 右键显式弹共享菜单：对格子本体和右上角删除按钮都生效，
            // 不再依赖自动 WM_CONTEXTMENU，右键不再偶发无反应。
            cell.MouseUp += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right) ShowCellContextMenu(cell, SafeScreenPoint(cell, e.Location));
            };
            x.MouseUp += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right) ShowCellContextMenu(cell, SafeScreenPoint(x, e.Location));
            };
            cell.MouseClick += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;   // 右键只弹菜单，不得触发打开
                if (_suppressCellClick) return;
                int idx = (int)((Control)sender).Tag;
                if (idx < 0 || idx >= _cfg.items.Count) return;
                string openPath = _cfg.items[idx].p;
                if (_flyout) CloseGroupFlyout();
                Open(openPath);
            };
            x.MouseClick += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;   // 右键不触发删除
                if (!_cfg.showDeleteBadges) return;
                int idx = (int)((Control)((Control)sender).Parent).Tag;
                RequestRemove(idx);
            };
            x.MouseEnter += delegate
            {
                if (!_cfg.showDeleteBadges) return;
                xHover = true;
                x.Visible = true;
                x.Invalidate();
            };
            x.MouseLeave += delegate { xHover = false; x.Invalidate(); cell.BeginInvoke(clearHover); };
        }

        void BuildGroupCell(Panel cell, CellState state, int cw, int ch)
        {
            bool hover = false;
            Label x = new Label();
            bool xHover = false;
            x.Text = "";
            x.BackColor = Color.Transparent;
            x.Bounds = new Rectangle(cw - S(20), S(2), S(16), S(16));
            x.Cursor = Cursors.Hand;
            x.Paint += delegate (object sender, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (xHover)
                {
                    GraphicsPath rp = BadgePath();
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(196, 43, 28)))
                        g.FillPath(br, rp);
                }
                DrawControlGlyph(g, x.Width, x.Height, true, xHover ? Color.White : _pal.Dim);
            };
            x.Visible = false;
            cell.Controls.Add(x);

            cell.Paint += delegate (object sender, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                GraphicsPath cellPath = CellPath(false);
                using (SolidBrush br = new SolidBrush(hover ? _pal.Hover : _pal.Cell))
                    g.FillPath(br, cellPath);
                if (hover && _pal.HoverLine != Color.Empty)
                {
                    using (Pen hp = new Pen(_pal.HoverLine))
                        g.DrawPath(hp, CellPath(true));
                }

                Color tileColor = hover ? _pal.HoverText : _pal.Text;
                using (GraphicsPath rp = RoundPath(state.tileBounds, S(5)))
                {
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(24, tileColor)))
                        g.FillPath(br, rp);
                    using (Pen pen = new Pen(Color.FromArgb(45, tileColor)))
                        g.DrawPath(pen, rp);
                }

                g.InterpolationMode = InterpolationMode.Default;
                Bitmap[] icons = state.icons;
                if (icons != null)
                {
                    for (int i = 0; i < icons.Length; i++)
                    {
                        Bitmap icon = icons[i];
                        if (icon == null) continue;
                        int column = i % state.columns;
                        int row = i / state.columns;
                        g.DrawImage(icon, new Rectangle(state.startX + column * (state.iconW + S(1)),
                            state.startY + row * (state.iconH + S(1)), state.iconW, state.iconH));
                    }
                }
                if (state.countText != null)
                {
                    int badge = S(14);
                    Rectangle badgeRect = new Rectangle(state.tileBounds.Right - badge + S(2),
                        state.tileBounds.Bottom - badge + S(2), badge, badge);
                    using (GraphicsPath bp = RoundPath(badgeRect, badge / 2))
                    using (SolidBrush bb = new SolidBrush(_pal.Accent))
                        g.FillPath(bb, bp);
                    using (SolidBrush tb = new SolidBrush(_pal.BadgeText))
                        g.DrawString(state.countText, BadgeFont(), tb, badgeRect, BadgeFormat());
                }
                Rectangle title = new Rectangle(S(3), ch - S(18), cw - S(6), S(16));
                using (SolidBrush tb = new SolidBrush(hover ? _pal.HoverText : _pal.Text))
                    g.DrawString(state.groupName == null ? "" : state.groupName, CellFont(), tb, title, CellFormat());
            };

            cell.MouseEnter += delegate { hover = true; xHover = false; x.Visible = _cfg.showDeleteBadges; cell.Invalidate(); };
            MethodInvoker clearHover = delegate
            {
                if (cell.IsDisposed) return;
                if (!cell.ClientRectangle.Contains(cell.PointToClient(Cursor.Position)))
                {
                    hover = false;
                    xHover = false;
                    x.Visible = false;
                    cell.Invalidate();
                }
            };
            cell.MouseLeave += delegate { cell.BeginInvoke(clearHover); };
            cell.MouseDown += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                _contextCell = cell;
                hover = false;
                xHover = false;
                x.Visible = false;
                cell.Invalidate();

                Point screen;
                try { screen = cell.PointToScreen(e.Location); }
                catch { screen = Cursor.Position; }
                int now = Environment.TickCount;
                bool second = _groupMenuId != null &&
                    string.Equals(_groupMenuId, state.groupId, StringComparison.OrdinalIgnoreCase) &&
                    unchecked((uint)(now - _groupMenuClickAt)) <= (uint)SystemInformation.DoubleClickTime &&
                    Math.Abs(screen.X - _groupMenuPoint.X) <= SystemInformation.DoubleClickSize.Width &&
                    Math.Abs(screen.Y - _groupMenuPoint.Y) <= SystemInformation.DoubleClickSize.Height;
                if (second || e.Clicks >= 2)
                {
                    // 右键双击：取消待弹出的菜单，直接执行整组。
                    CancelGroupMenu();
                    RunGroup(state.groupId);
                    if (_app != null) _app.CloseGroupFlyouts();
                    else if (_standaloneGroupFlyout != null && !_standaloneGroupFlyout.IsDisposed)
                        _standaloneGroupFlyout.CloseGroupFlyout();
                    return;
                }

                // 右键单击：先等待一个双击间隔，确认没有第二次右键后再弹菜单。
                CancelGroupMenu();
                _groupMenuCell = cell;
                _groupMenuId = state.groupId;
                _groupMenuPoint = screen;
                _groupMenuClickAt = now;
                Timer timer = new Timer();
                _groupMenuTimer = timer;
                timer.Interval = Math.Max(200, SystemInformation.DoubleClickTime);
                timer.Tick += delegate
                {
                    if (!ReferenceEquals(_groupMenuTimer, timer)) return;
                    _groupMenuTimer = null;
                    timer.Stop();
                    timer.Dispose();
                    Control target = _groupMenuCell;
                    string id = _groupMenuId;
                    _groupMenuCell = null;
                    _groupMenuId = null;
                    if (target == null || target.IsDisposed || !Visible) return;
                    if (!string.Equals(target.Tag as string, id, StringComparison.OrdinalIgnoreCase)) return;
                    if (FindGroup(id) == null) return;
                    // 光标必须仍停留在原分组格上，期间点过别处就不再补弹菜单。
                    Point nowPos = Cursor.Position;
                    if (!target.ClientRectangle.Contains(target.PointToClient(nowPos))) return;
                    ShowCellContextMenu(target, _groupMenuPoint);
                };
                timer.Start();
            };
            cell.MouseClick += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                CancelGroupMenu();
                if (e.Clicks >= 2) return;   // 双击不再重复打开弹出层
                if (!_suppressCellClick) OpenGroupPanel(state.groupId, cell);
            };
            // 左键按住并移动超过阈值：整组拖动到新位置（点击仍然打开弹出层）
            cell.MouseDown += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                _cellDragStart = e.Location;
                _cellDragIndex = -1;
                _cellDragPath = null;
                _cellDragGroupId = state.groupId;
                if (_pathTip != null) _pathTip.Hide(cell);
            };
            cell.MouseMove += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || _cellDragActive) return;
                if (!string.Equals(_cellDragGroupId, state.groupId, StringComparison.OrdinalIgnoreCase)) return;
                int distance = Math.Abs(e.X - _cellDragStart.X) + Math.Abs(e.Y - _cellDragStart.Y);
                if (distance < Math.Max(4, S(6))) return;
                DragGroup(cell, state.groupId);
            };
            cell.QueryContinueDrag += OnCellQueryContinueDrag;
            cell.GiveFeedback += OnCellGiveFeedback;
            x.MouseClick += delegate (object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;   // 右键不触发删除
                if (_cfg.showDeleteBadges) DeleteGroup(state.groupId);
            };
            x.MouseEnter += delegate
            {
                if (!_cfg.showDeleteBadges) return;
                xHover = true;
                x.Visible = true;
                x.Invalidate();
            };
            x.MouseLeave += delegate { xHover = false; x.Invalidate(); cell.BeginInvoke(clearHover); };
        }

        // 整组拖动：一个分组格作为拖动源，落点只决定整组插到哪个位置
        void DragGroup(Control cell, string groupId)
        {
            _cellDragActive = true;
            _cellDragIndex = -1;
            _cellDragPath = null;
            _cellDragGroupId = groupId;
            _deleteDraggedOnDrop = false;
            _suppressCellClick = true;
            try
            {
                DataObject data = new DataObject();
                data.SetData(InternalGroupFormat, groupId);
                cell.DoDragDrop(data, DragDropEffects.Move);
            }
            catch (Exception ex) { LogError("DragGroup", ex); }
            finally { CompleteCellDrag(true); }
        }

        bool UpdateEntryState(CellState state, Entry entry, int index)
        {
            bool changed = false;
            if (!string.Equals(state.path, entry.p, StringComparison.Ordinal))
            {
                state.path = entry.p;
                state.icon = GetScaledIcon(entry.p, S(30));
                changed = true;
            }
            string name = GetName(index);
            if (!string.Equals(state.name, name, StringComparison.Ordinal))
            {
                state.name = name;
                changed = true;
            }
            return changed;
        }

        bool UpdateGroupState(CellState state, Group group, int cw, int ch)
        {
            bool changed = state.members == null ||
                !string.Equals(state.groupName, group.name, StringComparison.Ordinal);
            state.groupName = group.name;
            List<Entry> members = GroupEntries(group.id);
            if (!changed)
            {
                if (state.members.Count != members.Count) changed = true;
                else
                {
                    for (int i = 0; i < members.Count; i++)
                    {
                        if (!ReferenceEquals(state.members[i], members[i]) ||
                            !string.Equals(state.members[i].p, members[i].p, StringComparison.Ordinal))
                        {
                            changed = true;
                            break;
                        }
                    }
                }
            }
            state.members = members;
            if (!changed) return false;

            int area = S(30);
            state.tileBounds = new Rectangle((cw - area) / 2, S(3), area, area);
            int shown = Math.Min(4, members.Count);
            state.columns = shown <= 1 ? 1 : 2;
            state.rows = shown <= 2 ? 1 : 2;
            int gap = S(1);
            int iconW = shown <= 1 ? S(24) : (area - gap) / 2;
            int iconH = shown <= 1 ? S(24) : (area - gap) / 2;
            state.iconW = iconW;
            state.iconH = iconH;
            int gridW = state.columns * iconW + (state.columns - 1) * gap;
            int gridH = state.rows * iconH + (state.rows - 1) * gap;
            state.startX = state.tileBounds.Left + (area - gridW) / 2;
            state.startY = state.tileBounds.Top + (area - gridH) / 2;
            state.icons = new Bitmap[shown];
            for (int i = 0; i < shown; i++) state.icons[i] = GetScaledIcon(members[i].p, iconW);
            state.countText = members.Count > 1
                ? (members.Count > 99 ? "99+" : members.Count.ToString()) : null;
            return true;
        }

        void UpdateCellTip(Panel cell, CellState state)
        {
            if (_pathTip == null || state.tipPath == state.path) return;
            state.tipPath = state.path;
            _pathTip.SetToolTip(cell, state.path);
            if (cell.Controls.Count > 0) _pathTip.SetToolTip(cell.Controls[0], state.path);
        }

        void ClearCellTip(Control c)
        {
            if (_pathTip == null || c == null) return;
            _pathTip.SetToolTip(c, "");
            if (c.Controls.Count > 0) _pathTip.SetToolTip(c.Controls[0], "");
        }

        void TeardownCells()
        {
            if (_pathTip != null) _pathTip.RemoveAll();
            for (int i = _host.Controls.Count - 1; i >= 0; i--)
            {
                Control old = _host.Controls[i];
                old.ContextMenuStrip = null;
                old.Dispose();
            }
            _host.Controls.Clear();
            _cellStates.Clear();
        }

        internal void CloseGroupFlyout()
        {
            if (IsDisposed) return;
            if (_flyoutDismissTimer != null) _flyoutDismissTimer.Stop();
            _exitConfirmed = true;
            if (_app != null) _app.RemoveFlyout(this);
            if (_flyoutOwner != null)
            {
                if (ReferenceEquals(_flyoutOwner._standaloneGroupFlyout, this))
                    _flyoutOwner._standaloneGroupFlyout = null;
                _flyoutOwner = null;
            }
            Close();
        }

        void DragCell(Control cell, string path)
        {
            _cellDragActive = true;
            _cellDragPath = path;
            _deleteDraggedOnDrop = false;
            _suppressCellClick = true;
            try
            {
                DataObject data = new DataObject();
                data.SetData(InternalDragFormat, path);
                data.SetData(InternalDragIndexFormat, _cellDragIndex);
                cell.DoDragDrop(data, DragDropEffects.Move);
            }
            catch (Exception ex) { LogError("DragCell", ex); }
            finally { CompleteCellDrag(true); }
        }

        void OnCellQueryContinueDrag(object sender, QueryContinueDragEventArgs e)
        {
            if (!_cellDragActive) return;
            if (e.Action == DragAction.Cancel || e.EscapePressed)
            {
                _deleteDraggedOnDrop = false;
                ClearDragLine();
                return;
            }
            PeekForm overPanel = _app != null ? _app.FindPanelAt(Cursor.Position) : null;
            bool overOtherPanel = overPanel != null && overPanel != this;
            if (!string.IsNullOrEmpty(_cellDragGroupId)) return;   // 整组拖动不提供拖出删除
            if (!ClientRectangle.Contains(PointToClient(Cursor.Position)))
            {
                if (overOtherPanel) ClearDragLine();
                else
                {
                    ShowDragDeleteHint();
                    if (e.Action == DragAction.Drop)
                    {
                        _deleteDraggedOnDrop = true;
                        ClearDragLine();
                    }
                }
            }
        }

        void OnCellGiveFeedback(object sender, GiveFeedbackEventArgs e)
        {
            if (!_cellDragActive) return;
            if (!string.IsNullOrEmpty(_cellDragGroupId))
            {
                e.UseDefaultCursors = true;   // 整组拖动不会拖出删除，不显示手型
                return;
            }
            bool outside = !ClientRectangle.Contains(PointToClient(Cursor.Position));
            PeekForm overPanel = _app != null ? _app.FindPanelAt(Cursor.Position) : null;
            bool overOtherPanel = overPanel != null && overPanel != this;
            e.UseDefaultCursors = !outside || overOtherPanel;
            if (outside && !overOtherPanel) Cursor.Current = Cursors.Hand;
        }

        void ShowDragDeleteHint()
        {
            bool first = !_dragLineDeleteHint;
            if (!first) return;
            _lastDragLineCell = null;
            _lastDragLinePath = null;
            _lastDragLineZone = 0;
            EnsureDragLine();
            int maxWidth = Math.Max(S(72), ClientRectangle.Width - S(16));
            int desiredWidth = Math.Max(S(112), _host.Width - S(16));
            int width = Math.Min(S(236), Math.Min(desiredWidth, maxWidth));
            bool compact = width < _dragLine.Font.Size * 14f;
            int textWidth = Math.Max(S(20), width - (compact ? S(14) : S(36)));
            int height;
            using (Graphics g = _dragLine.CreateGraphics())
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Center;
                SizeF measured = g.MeasureString(L.T("DragOutRemoveHint"),
                    _dragLine.Font, textWidth, sf);
                height = Math.Max(S(36), (int)Math.Ceiling(measured.Height + S(8)));
            }
            int x = _host.Left + Math.Max(0, (_host.Width - width) / 2);
            int y = _host.Top + (_host.Height - height) / 2;
            _dragLineHint = new Rectangle(x, y, width, height);
            _dragLineDeleteHint = true;
            if (first) _dragLineShownAt = Environment.TickCount;
            if (_dragLineTimer == null) CreateDragLineTimer();
            if (!_dragLineTimer.Enabled) _dragLineTimer.Start();
            if (first) _dragLine.RenderDeleteHint(_dragLineHint, 0f);
        }

        void EnsureDragLine()
        {
            if (_dragLine == null)
            {
                _dragLine = new DragLineOverlay(_s, this);
            }
            _dragLine.Position(ClientRectangle);
        }

        void CreateDragLineTimer()
        {
            _dragLineTimer = new Timer();
            _dragLineTimer.Interval = 16;
            _dragLineTimer.Tick += delegate
            {
                if ((!_cellDragActive && string.IsNullOrEmpty(_previewDragPath)) || _dragLine == null)
                {
                    if (_dragLineTimer != null) _dragLineTimer.Stop();
                    return;
                }
                int tick = Environment.TickCount;
                float appear = Math.Max(0f, Math.Min(1f,
                    (tick - _dragLineShownAt) / 90f));
                appear = appear * appear * (3f - 2f * appear);
                float pulse = appear * (0.94f + 0.06f *
                    (0.5f + 0.5f * (float)Math.Sin(
                        (tick - _dragLineShownAt) * 2.0 * Math.PI / 1100.0)));
                if (_dragLineDeleteHint)
                {
                    _dragLine.RenderDeleteHint(_dragLineHint, pulse);
                    return;
                }
                if (_dragLineGroupHint)
                {
                    _dragLine.RenderGroup(_dragLineGroupArea, pulse);
                    return;
                }
                if (_dragLineGoal.IsEmpty)
                {
                    _dragLineTimer.Stop();
                    return;
                }
                float move = Math.Max(0f, Math.Min(1f,
                    (tick - _dragLineMoveStarted) / 140f));
                float ease = 1f - (1f - move) * (1f - move) * (1f - move);
                float x = _dragLineFrom.X + (_dragLineGoal.X - _dragLineFrom.X) * ease;
                float y = _dragLineFrom.Y + (_dragLineGoal.Y - _dragLineFrom.Y) * ease;
                float width = _dragLineFrom.Width + (_dragLineGoal.Width - _dragLineFrom.Width) * ease;
                float height = _dragLineFrom.Height + (_dragLineGoal.Height - _dragLineFrom.Height) * ease;
                _dragLineCurrent = new Rectangle((int)Math.Round(x), (int)Math.Round(y),
                    (int)Math.Round(width), (int)Math.Round(height));
                _dragLine.Render(new RectangleF(x, y, width, height),
                    _dragLineHorizontal, pulse);
            };
        }

        // 停留确认建组：拖动默认是插入排序，光标停在未分组格子中央超过 GroupDwellMs
        // 才切换为叠放建组，从而把「排序」与「建组」在时间上分开，消除同一区域抢手势。
        void CreateGroupDwellTimer()
        {
            _groupDwellTimer = new Timer();
            _groupDwellTimer.Interval = 30;
            _groupDwellTimer.Tick += delegate
            {
                Control cell = _groupDwellCell;
                if (cell == null || _groupDwellStarted == 0)
                {
                    if (_groupDwellTimer != null) _groupDwellTimer.Stop();
                    return;
                }
                if ((!_cellDragActive && string.IsNullOrEmpty(_previewDragPath)) ||
                    cell.IsDisposed)
                {
                    ResetGroupDwell();
                    return;
                }
                if (Environment.TickCount - _groupDwellStarted < GroupDwellMs) return;
                if (_dragLineDeleteHint) { ResetGroupDwell(); return; }
                if (_groupDwellConfirmed)
                {
                    if (_groupDwellTimer != null) _groupDwellTimer.Stop();
                    return;
                }
                Point local = cell.PointToClient(Cursor.Position);
                if (!cell.ClientRectangle.Contains(local) || AtInsertEdge(cell, local))
                {
                    ResetGroupDwell();
                    return;
                }
                _groupDwellConfirmed = true;
                _lastDragLineCell = cell;
                _lastDragLineZone = 2;
                ShowGroupDropHint(cell);
                if (_groupDwellTimer != null) _groupDwellTimer.Stop();
            };
            _groupDwellTimer.Start();
        }

        void ArmGroupDwell(Control cell)
        {
            if (!ReferenceEquals(cell, _groupDwellCell))
            {
                _groupDwellCell = cell;
                _groupDwellStarted = Environment.TickCount;
                _groupDwellConfirmed = false;
            }
            else
            {
                if (_groupDwellStarted == 0)
                {
                    _groupDwellStarted = Environment.TickCount;
                    _groupDwellConfirmed = false;
                }
                if (_groupDwellConfirmed) return;
            }
            if (_groupDwellTimer == null) CreateGroupDwellTimer();
            else if (!_groupDwellTimer.Enabled) _groupDwellTimer.Start();
        }

        void ResetGroupDwell()
        {
            _groupDwellCell = null;
            _groupDwellStarted = 0;
            _groupDwellConfirmed = false;
            if (_groupDwellTimer != null) _groupDwellTimer.Stop();
        }

        Control FindDropCell(Control target)
        {
            Control current = target;
            while (current != null)
            {
                if (current.Tag is int || current.Tag is string) return current;
                current = current.Parent;
            }
            if (target == _host || (target != null && _host.Contains(target)))
            {
                Point p = _host.PointToClient(Cursor.Position);
                for (int i = 0; i < _host.Controls.Count; i++)
                    if (_host.Controls[i].Bounds.Contains(p)) return _host.Controls[i];
            }
            return null;
        }

        void ShowGroupDropHint(Control cell)
        {
            Rectangle clientArea = new Rectangle(_host.Left + cell.Left,
                _host.Top + cell.Top, cell.Width, cell.Height);
            EnsureDragLine();
            _dragLineDeleteHint = false;
            _dragLineGroupHint = true;
            _dragLineGroupArea = clientArea;
            _dragLineCurrent = Rectangle.Empty;
            _dragLineGoal = Rectangle.Empty;
            bool groupFirst = _dragLineShownAt == 0;
            if (groupFirst) _dragLineShownAt = Environment.TickCount;
            if (_dragLineTimer == null) CreateDragLineTimer();
            _dragLineTimer.Start();
            _dragLine.RenderGroup(_dragLineGroupArea, groupFirst ? 0.35f : 1f);
        }

        // 未分组图标的中央区域用于叠放建组，两侧（横排）或上下（竖排）边缘用于插入定位。
        bool AtInsertEdge(Control cell, Point local)
        {
            int span = _horizontal ? cell.Width : cell.Height;
            int offset = _horizontal ? local.X : local.Y;
            int band = Math.Max(S(12), span / 4);
            return offset <= band || offset >= span - band;
        }

        // 落点区域：0 忽略、1 插入线、2 叠放建组。先用它做去重判断，
        // 避免同一格子上反复到来的拖动事件重复扫描整张可见列表。
        int DragZone(Control cell, int from, out Point dropLocal, out bool edgeInsert)
        {
            dropLocal = Point.Empty;
            edgeInsert = false;
            if (cell.Tag is string) { ResetGroupDwell(); return 2; }
            if (!(cell.Tag is int)) return 0;
            int to = (int)cell.Tag;
            if (to < 0 || to >= _cfg.items.Count || to == from) return 0;
            Entry targetEntry = _cfg.items[to];
            if (!string.Equals(_cfg.items[from].g ?? "", targetEntry.g ?? "", StringComparison.OrdinalIgnoreCase))
            {
                ResetGroupDwell();
                return 2;
            }
            // 主面板里两个未分组图标：默认插入排序；边缘永远排序，只有停在中央
            // 超过 GroupDwellMs 才切换为「叠放建组」，避免同一格子上两种手势抢区域。
            if (string.IsNullOrEmpty(targetEntry.g) && string.IsNullOrEmpty(_panel.groupId))
            {
                dropLocal = cell.PointToClient(Cursor.Position);
                if (AtInsertEdge(cell, dropLocal))
                {
                    ResetGroupDwell();
                    edgeInsert = true;
                    return 1;
                }
                ArmGroupDwell(cell);
                if (_groupDwellConfirmed && ReferenceEquals(cell, _groupDwellCell)) return 2;
                edgeInsert = true;
                return 1;
            }
            ResetGroupDwell();
            return 1;
        }

        void UpdateDragLine(Control target, string dragPath, int dragIndex)
        {
            string path = dragPath;
            if (string.IsNullOrEmpty(path)) path = _cellDragActive ? _cellDragPath : _previewDragPath;
            int from = ResolveDraggedIndex(path, dragIndex);
            if (from < 0) { ClearDragLine(); return; }
            Control cell = FindDropCell(target);
            if (cell == null) return;
            Point dropLocal;
            bool edgeInsert;
            int zone = DragZone(cell, from, out dropLocal, out edgeInsert);
            if (ReferenceEquals(cell, _lastDragLineCell) &&
                string.Equals(path, _lastDragLinePath, StringComparison.OrdinalIgnoreCase) &&
                zone == _lastDragLineZone) return;
            _lastDragLineCell = cell;
            _lastDragLinePath = path;
            _lastDragLineZone = zone;
            if (zone == 0) return;
            if (zone == 2)
            {
                ShowGroupDropHint(cell);
                return;
            }

            int to = (int)cell.Tag;
            Entry targetEntry = _cfg.items[to];
            List<Entry> visible = VisibleEntries();
            Entry dragged = _cfg.items[from];
            int fromVisible = -1, toVisible = -1;
            for (int i = 0; i < visible.Count; i++)
            {
                if (ReferenceEquals(visible[i], dragged)) fromVisible = i;
                if (ReferenceEquals(visible[i], targetEntry)) toVisible = i;
            }
            bool after = edgeInsert
                ? (_horizontal ? dropLocal.X >= cell.Width / 2 : dropLocal.Y >= cell.Height / 2)
                : (fromVisible >= 0 && toVisible >= 0 ? fromVisible < toVisible : from < to);
            _lastDragLineAfter = after;
            ShowInsertLine(cell, after);
        }

        // 在指定格子的前/后画出插入线（条目拖动与整组拖动共用）
        // 插入提示统一为竖向虚线：画在目标格子左/右边缘，横排竖排都一致
        void ShowInsertLine(Control cell, bool after)
        {
            int thickness = 1;
            _dragLineHorizontal = true;
            int length = Math.Max(S(12), cell.Height - S(24));
            int x = after ? cell.Right + cell.Margin.Right : cell.Left - cell.Margin.Left;
            Rectangle line = new Rectangle(x - thickness / 2,
                cell.Top + (cell.Height - length) / 2, thickness, length);

            Rectangle clientLine = new Rectangle(_host.Left + line.Left,
                _host.Top + line.Top, line.Width, line.Height);
            EnsureDragLine();
            _dragLineDeleteHint = false;
            _dragLineGroupHint = false;
            bool first = _dragLineCurrent.IsEmpty;
            Rectangle nextGoal = clientLine;
            int now = Environment.TickCount;
            if (first)
            {
                _dragLineCurrent = nextGoal;
                _dragLineFrom = nextGoal;
                _dragLineMoveStarted = now;
                _dragLineShownAt = now;
            }
            else if (nextGoal != _dragLineGoal)
            {
                float moveNow = Math.Max(0f, Math.Min(1f,
                    (now - _dragLineMoveStarted) / 140f));
                float easeNow = 1f - (1f - moveNow) * (1f - moveNow) * (1f - moveNow);
                _dragLineFrom = new RectangleF(
                    _dragLineFrom.X + (_dragLineGoal.X - _dragLineFrom.X) * easeNow,
                    _dragLineFrom.Y + (_dragLineGoal.Y - _dragLineFrom.Y) * easeNow,
                    _dragLineFrom.Width + (_dragLineGoal.Width - _dragLineFrom.Width) * easeNow,
                    _dragLineFrom.Height + (_dragLineGoal.Height - _dragLineFrom.Height) * easeNow);
                _dragLineMoveStarted = now;
            }
            _dragLineGoal = nextGoal;

            if (_dragLineTimer == null) CreateDragLineTimer();
            _dragLineTimer.Start();
            _dragLine.Render(_dragLineCurrent, _dragLineHorizontal, first ? 0.35f : 1f);
        }

        // 整组拖动只做位置插入：落点格子的左/右（或上/下）半边决定插到它前面还是后面，不做合并
        void UpdateGroupDragLine(Control target, string groupId)
        {
            if (string.IsNullOrEmpty(groupId) || !string.IsNullOrEmpty(_panel.groupId))
            {
                ClearDragLine();
                return;
            }
            Control cell = FindDropCell(target);
            if (cell == null) return;
            string ownTag = cell.Tag as string;
            if (ownTag != null && string.Equals(ownTag, groupId, StringComparison.OrdinalIgnoreCase))
            {
                ClearDragLine();
                return;
            }
            Point local = cell.PointToClient(Cursor.Position);
            bool after = _horizontal ? local.X >= cell.Width / 2 : local.Y >= cell.Height / 2;
            if (ReferenceEquals(cell, _lastDragLineCell) &&
                string.Equals(groupId, _lastDragLinePath, StringComparison.OrdinalIgnoreCase) &&
                _lastDragLineZone == 1 && _lastDragLineAfter == after) return;
            _lastDragLineCell = cell;
            _lastDragLinePath = groupId;
            _lastDragLineZone = 1;
            _lastDragLineAfter = after;
            ShowInsertLine(cell, after);
        }

        void ClearDragLine()
        {
            ResetGroupDwell();
            if (_dragLineTimer != null) _dragLineTimer.Stop();
            if (_dragLine != null) _dragLine.Hide();
            _lastDragLineCell = null;
            _lastDragLinePath = null;
            _lastDragLineZone = 0;
            _lastDragLineAfter = false;
            _dragLineCurrent = Rectangle.Empty;
            _dragLineGoal = Rectangle.Empty;
            _dragLineFrom = RectangleF.Empty;
            _dragLineHint = RectangleF.Empty;
            _dragLineGroupArea = RectangleF.Empty;
            _dragLineDeleteHint = false;
            _dragLineGroupHint = false;
            _dragLineMoveStarted = 0;
            _dragLineShownAt = 0;
        }

        void CompleteCellDrag(bool confirmRemoval)
        {
            ClearDragLine();
            string draggedPath = _cellDragPath;
            int draggedIndex = _cellDragIndex;
            bool removeDragged = _deleteDraggedOnDrop;
            _cellDragActive = false;
            _deleteDraggedOnDrop = false;
            _cellDragIndex = -1;
            _cellDragPath = null;
            _cellDragGroupId = null;
            _previewDragPath = null;
            bool pendingRemoval = removeDragged && confirmRemoval &&
                !_dragRemovalConfirmationPending && ResolveDraggedIndex(draggedPath, draggedIndex) >= 0;
            if (pendingRemoval)
            {
                _suppressCellClick = true;
                LogInfo("outside drop pending confirmation=" + draggedPath);
                _dragRemovalConfirmationPending = true;
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        try { ConfirmDraggedRemoval(draggedPath, draggedIndex); }
                        finally
                        {
                            _dragRemovalConfirmationPending = false;
                            ReleaseCellClickSoon();
                        }
                    });
                }
                else
                {
                    try { ConfirmDraggedRemoval(draggedPath, draggedIndex); }
                    finally
                    {
                        _dragRemovalConfirmationPending = false;
                        ReleaseCellClickSoon();
                    }
                }
            }
            else _suppressCellClick = false;
        }

        void ReleaseCellClickSoon()
        {
            if (IsDisposed)
            {
                _suppressCellClick = false;
                return;
            }
            if (_cellClickReleaseTimer == null)
            {
                _cellClickReleaseTimer = new Timer();
                _cellClickReleaseTimer.Interval = 220;
                _cellClickReleaseTimer.Tick += delegate
                {
                    _suppressCellClick = false;
                    _cellClickReleaseTimer.Stop();
                };
            }
            _cellClickReleaseTimer.Start();
        }

        int FindEntry(string path)
        {
            if (string.IsNullOrEmpty(path)) return -1;
            for (int i = 0; i < _cfg.items.Count; i++)
                if (string.Equals(_cfg.items[i].p, path, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        int IndexOfEntry(Entry entry)
        {
            for (int i = 0; i < _cfg.items.Count; i++)
                if (ReferenceEquals(_cfg.items[i], entry)) return i;
            return FindEntry(entry.p);
        }

        int ResolveDraggedIndex(string path, int sourceIndex)
        {
            if (sourceIndex >= 0 && sourceIndex < _cfg.items.Count &&
                string.Equals(_cfg.items[sourceIndex].p, path, StringComparison.OrdinalIgnoreCase))
                return sourceIndex;
            return FindEntry(path);
        }

        static bool ProcessedThisDrop(List<string> processed, string path)
        {
            for (int i = 0; i < processed.Count; i++)
                if (string.Equals(processed[i], path, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        bool MoveEntryAtIndex(int from, string groupId, Entry afterEntry)
        {
            if (from < 0 || from >= _cfg.items.Count) return false;
            if (!string.IsNullOrEmpty(groupId) && FindGroup(groupId) == null) return false;
            Entry moved = _cfg.items[from];
            if (string.Equals(moved.g ?? "", groupId ?? "", StringComparison.OrdinalIgnoreCase) &&
                afterEntry == null) return true;
            _cfg.items.RemoveAt(from);
            int insertion = _cfg.items.Count;
            if (afterEntry != null)
            {
                int after = IndexOfEntry(afterEntry);
                if (after >= 0) insertion = after + 1;
            }
            else if (!string.IsNullOrEmpty(groupId))
            {
                for (int i = _cfg.items.Count - 1; i >= 0; i--)
                    if (string.Equals(_cfg.items[i].g, groupId, StringComparison.OrdinalIgnoreCase))
                    { insertion = i + 1; break; }
            }
            else
            {
                for (int i = _cfg.items.Count - 1; i >= 0; i--)
                    if (string.IsNullOrEmpty(_cfg.items[i].g)) { insertion = i + 1; break; }
            }
            if (insertion < 0) insertion = 0;
            if (insertion > _cfg.items.Count) insertion = _cfg.items.Count;
            moved.g = string.IsNullOrEmpty(groupId) ? null : groupId;
            _cfg.items.Insert(insertion, moved);
            List<string> gone = NormalizeGroups();
            Save();
            RefreshForms();
            CloseDissolvedGroups(gone);
            return true;
        }

        bool GroupDraggedEntry(int from, int targetIndex)
        {
            if (from < 0 || from >= _cfg.items.Count) return false;
            if (targetIndex < 0 || targetIndex >= _cfg.items.Count || from == targetIndex) return false;
            Entry targetEntry = _cfg.items[targetIndex];
            string groupId = targetEntry.g;
            if (string.IsNullOrEmpty(groupId))
            {
                Group group = new Group();
                group.id = Guid.NewGuid().ToString("N");
                group.name = GetName(targetIndex);
                _cfg.groups.Add(group);
                groupId = group.id;
                targetEntry.g = groupId;
            }
            return MoveEntryAtIndex(from, groupId, targetEntry);
        }

        // 组成员不足两个时自动解散：组内只剩一个图标时把它退回未分组，空分组直接删除。
        // 返回被解散的分组 ID，调用方据此关闭对应的组面板与弹出层。
        static List<string> DissolveSmallGroups(Config c)
        {
            if (c == null || c.groups == null || c.groups.Count == 0) return null;
            if (c.items == null) c.items = new List<Entry>();
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> last = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < c.items.Count; i++)
            {
                Entry entry = c.items[i];
                if (entry == null || string.IsNullOrEmpty(entry.g)) continue;
                int count;
                counts.TryGetValue(entry.g, out count);
                counts[entry.g] = count + 1;
                last[entry.g] = i;
            }
            List<string> gone = null;
            for (int i = c.groups.Count - 1; i >= 0; i--)
            {
                Group group = c.groups[i];
                if (group == null) { c.groups.RemoveAt(i); continue; }
                int count;
                counts.TryGetValue(group.id ?? "", out count);
                if (count >= 2) continue;
                if (count == 1)
                {
                    int only;
                    if (last.TryGetValue(group.id, out only)) c.items[only].g = null;
                }
                c.groups.RemoveAt(i);
                if (gone == null) gone = new List<string>();
                gone.Add(group.id);
            }
            return gone;
        }

        List<string> NormalizeGroups() { return DissolveSmallGroups(_cfg); }

        // 解散后关闭不再有效的容器：组面板、临时弹出层，以及本面板自身属于该组的情况。
        // 关闭推迟到消息循环，避免在 OLE 拖放/点击回调里销毁正在处理事件的面板。
        void CloseDissolvedGroups(List<string> gone)
        {
            if (gone == null || gone.Count == 0 || IsDisposed) return;
            if (!IsHandleCreated)
            {
                CloseDissolvedGroupsNow(gone);
                return;
            }
            try
            {
                BeginInvoke((MethodInvoker)delegate { CloseDissolvedGroupsNow(gone); });
            }
            catch (Exception ex) { LogError("CloseDissolvedGroups", ex); }
        }

        void CloseDissolvedGroupsNow(List<string> gone)
        {
            if (IsDisposed) return;
            for (int i = 0; i < gone.Count; i++)
            {
                string groupId = gone[i];
                if (_app != null)
                {
                    _app.CloseGroupPanels(groupId);
                    continue;
                }
                if (_standaloneGroupFlyout != null && !_standaloneGroupFlyout.IsDisposed &&
                    string.Equals(_standaloneGroupFlyout.GroupId, groupId, StringComparison.OrdinalIgnoreCase))
                    _standaloneGroupFlyout.CloseGroupFlyout();
                if (string.Equals(_panel.groupId, groupId, StringComparison.OrdinalIgnoreCase))
                    _panel.groupId = null;
            }
        }

        void DeleteGroup(string groupId)
        {
            Group group = FindGroup(groupId);
            if (group == null) return;
            if (MessageBox.Show(this, L.T("DeleteGroupConfirm"), "EdgePeek",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            for (int i = 0; i < _cfg.items.Count; i++)
                if (string.Equals(_cfg.items[i].g, groupId, StringComparison.OrdinalIgnoreCase))
                    _cfg.items[i].g = null;
            _cfg.groups.Remove(group);
            for (int i = _cfg.panels.Count - 1; i >= 0; i--)
                if (string.Equals(_cfg.panels[i].groupId, groupId, StringComparison.OrdinalIgnoreCase))
                    _cfg.panels.RemoveAt(i);
            if (string.Equals(_panel.groupId, groupId, StringComparison.OrdinalIgnoreCase))
                _panel.groupId = null;
            Save();
            if (_app != null) _app.CloseGroupPanels(groupId);
            RefreshForms();
        }

        void StartGroupRename(Control cell, Group group)
        {
            if (cell == null || group == null) return;
            TextBox box = new TextBox();
            box.Text = group.name;
            box.ForeColor = _pal.Text;
            box.BackColor = _pal.Cell;
            box.Font = new Font("Microsoft YaHei UI", 9.5f * _s);
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Bounds = new Rectangle(S(4), cell.Height - S(26), cell.Width - S(8), S(18));
            bool done = false;
            EventHandler commit = delegate
            {
                if (done) return;
                done = true;
                string value = box.Text.Trim();
                if (!string.IsNullOrEmpty(value)) group.name = value;
                Save();
                RefreshForms();
            };
            box.KeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; commit(null, null); }
                else if (e.KeyCode == Keys.Escape) { e.Handled = true; e.SuppressKeyPress = true; done = true; RefreshForms(); }
            };
            box.Leave += commit;
            cell.Controls.Add(box);
            box.BringToFront();
            box.Focus();
            box.SelectAll();
        }

        // 把可见插槽（未分组条目或折叠分组）映射回当前面板上的格子控件
        Entry FirstMember(string groupId)
        {
            if (string.IsNullOrEmpty(groupId)) return null;
            for (int i = 0; i < _cfg.items.Count; i++)
                if (string.Equals(_cfg.items[i].g, groupId, StringComparison.OrdinalIgnoreCase))
                    return _cfg.items[i];
            return null;
        }

        // 插入线当前落在哪个可见插槽之前（返回插槽下标，slots.Count 表示容器末尾）
        // 每次落点只建一次「插槽→格子」映射（O(n)），不再对每个插槽都扫描控件+条目（旧实现 O(n²)）。
        int InsertionSlotAtDragLine(List<object> slots)
        {
            int insertion = slots.Count;
            if (_dragLineGoal.IsEmpty) return insertion;

            Dictionary<Entry, Control> cellByEntry = new Dictionary<Entry, Control>();
            Dictionary<string, Control> cellByGroup = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _host.Controls.Count; i++)
            {
                Control c = _host.Controls[i];
                object tag = c.Tag;
                if (tag is int)
                {
                    int gi = (int)tag;
                    if (gi >= 0 && gi < _cfg.items.Count)
                    {
                        Entry e = _cfg.items[gi];
                        if (!cellByEntry.ContainsKey(e)) cellByEntry[e] = c;
                    }
                }
                else if (tag is string)
                {
                    string sid = (string)tag;
                    if (!cellByGroup.ContainsKey(sid)) cellByGroup[sid] = c;
                }
            }

            float x = _dragLineGoal.X + _dragLineGoal.Width / 2f;
            float y = _dragLineGoal.Y + _dragLineGoal.Height / 2f;
            if (!_horizontal)
            {
                // 竖排时插入线是竖向的，y 落在目标格中间，无法用中心比较区分前/后，
                // 直接由所在格子加 _lastDragLineAfter 决定插槽。
                for (int i = 0; i < slots.Count; i++)
                {
                    Control cell = CellForSlotMapped(slots[i], cellByEntry, cellByGroup);
                    if (cell == null) continue;
                    float top = _host.Top + cell.Top;
                    if (y >= top && y <= top + cell.Height)
                        return _lastDragLineAfter ? i + 1 : i;
                }
            }
            for (int i = 0; i < slots.Count; i++)
            {
                Control cell = CellForSlotMapped(slots[i], cellByEntry, cellByGroup);
                if (cell == null) continue;
                float centerX = _host.Left + cell.Left + cell.Width / 2f;
                float centerY = _host.Top + cell.Top + cell.Height / 2f;
                if ((_horizontal && x < centerX) || (!_horizontal && y < centerY))
                {
                    insertion = i;
                    break;
                }
            }
            return insertion;
        }

        static Control CellForSlotMapped(object slot, Dictionary<Entry, Control> cellByEntry,
            Dictionary<string, Control> cellByGroup)
        {
            Entry entry = slot as Entry;
            if (entry != null)
            {
                Control c;
                if (cellByEntry.TryGetValue(entry, out c)) return c;
                return null;
            }
            Group group = slot as Group;
            if (group != null)
            {
                Control g;
                if (cellByGroup.TryGetValue(group.id, out g)) return g;
            }
            return null;
        }

        bool ReorderAtInsertionLine(int from)
        {
            if (from < 0 || from >= _cfg.items.Count || _dragLineGoal.IsEmpty) return false;
            // 按可见插槽而不是可见条目定位：折叠分组也占一个插槽，
            // 否则跨越分组时锚点会被跳过，出现「放在组前面却落到组后面」。
            List<object> slots = VisibleSlots();
            int insertion = InsertionSlotAtDragLine(slots);
            Entry moved = _cfg.items[from];
            // 锚点是「插入到它之前」的条目；落在折叠分组上时取该组第一个成员，null 表示容器末尾
            Entry anchorEntry = null;
            if (insertion < slots.Count)
            {
                anchorEntry = slots[insertion] as Entry;
                if (anchorEntry == null)
                {
                    Group group = slots[insertion] as Group;
                    if (group != null) anchorEntry = FirstMember(group.id);
                }
            }
            if (ReferenceEquals(anchorEntry, moved)) return true;
            _cfg.items.RemoveAt(from);
            int globalInsertion = _cfg.items.Count;
            if (anchorEntry != null)
            {
                int anchorIndex = IndexOfEntry(anchorEntry);
                if (anchorIndex >= 0) globalInsertion = anchorIndex;
            }
            else
            {
                for (int i = _cfg.items.Count - 1; i >= 0; i--)
                    if (string.Equals(_cfg.items[i].g, moved.g, StringComparison.OrdinalIgnoreCase))
                    { globalInsertion = i + 1; break; }
            }
            if (globalInsertion > _cfg.items.Count) globalInsertion = _cfg.items.Count;
            _cfg.items.Insert(globalInsertion, moved);
            Save();
            RefreshForms();
            return true;
        }

        // 整组拖动落点：把该组全部成员按当前顺序整体搬到插入线的位置
        bool ReorderGroupAtInsertionLine(string groupId)
        {
            if (string.IsNullOrEmpty(groupId) || _dragLineGoal.IsEmpty) return false;
            if (!string.IsNullOrEmpty(_panel.groupId)) return false;   // 组面板里没有分组格可排
            Group group = FindGroup(groupId);
            if (group == null) return false;
            List<Entry> members = GroupEntries(groupId);
            if (members.Count == 0) return false;
            List<object> slots = VisibleSlots();
            int insertion = InsertionSlotAtDragLine(slots);
            Entry anchor = null;
            if (insertion < slots.Count)
            {
                anchor = slots[insertion] as Entry;
                if (anchor == null)
                {
                    Group target = slots[insertion] as Group;
                    if (target != null) anchor = FirstMember(target.id);
                }
            }
            for (int i = 0; i < members.Count; i++)
                if (ReferenceEquals(members[i], anchor)) return true;   // 已经在该位置
            for (int i = 0; i < members.Count; i++) _cfg.items.Remove(members[i]);
            int globalInsertion = _cfg.items.Count;
            if (anchor != null)
            {
                int anchorIndex = IndexOfEntry(anchor);
                if (anchorIndex >= 0) globalInsertion = anchorIndex;
            }
            for (int i = members.Count - 1; i >= 0; i--) _cfg.items.Insert(globalInsertion, members[i]);
            Save();
            RefreshForms();
            return true;
        }

        bool ReorderDraggedEntry(string path, Point screenPoint, Control dropTarget, int sourceIndex)
        {
            int from = ResolveDraggedIndex(path, sourceIndex);
            if (from < 0) return false;
            Control cell = FindDropCell(dropTarget);
            if (cell == null)
            {
                if (!_dragLineGoal.IsEmpty) return ReorderAtInsertionLine(from);
                return MoveEntryAtIndex(from, _panel.groupId, null);
            }
            // 落点上正显示插入线时就按插入线位置排序（主面板边缘插入与组内排序共用同一路径）。
            // 不要求落点格与上次更新插入线的格子是同一个控件：插入线本身已经是权威状态，
            // 分组提示/拖出提示/离开面板都会同时清空它，不会留下过期位置。
            if (!(cell.Tag is int && (int)cell.Tag == from) &&
                !_dragLineGroupHint && !_dragLineDeleteHint && !_dragLineGoal.IsEmpty &&
                ReorderAtInsertionLine(from))
                return true;
            if (cell.Tag is string)
                return MoveEntryAtIndex(from, (string)cell.Tag, null);
            int to = (int)cell.Tag;
            if (to < 0 || to >= _cfg.items.Count || to == from) return false;
            Entry moved = _cfg.items[from];
            Entry target = _cfg.items[to];
            if (!string.Equals(moved.g ?? "", target.g ?? "", StringComparison.OrdinalIgnoreCase) ||
                (string.IsNullOrEmpty(target.g) && string.IsNullOrEmpty(_panel.groupId)))
                return GroupDraggedEntry(from, to);
            _cfg.items.RemoveAt(from);
            int insertion = to > from ? to : to + 1;
            if (insertion > _cfg.items.Count) insertion = _cfg.items.Count;
            _cfg.items.Insert(insertion, moved);
            Save();
            RefreshForms();
            return true;
        }

        // 不显示滚动条：内容变化时同步收缩或增高，避免留下大片空白背景
        // ensureLayout=false 用于 Rebuild 末尾：布局要么刚由 ResumeLayout 完成，要么本来就无需变化。
        void AutoGrow(bool ensureLayout = true)
        {
            if (_autoGrowing || IsDisposed || ClientSize.Width < 10 || _suppressStartupLayout) return;
            _autoGrowing = true;
            try
            {
                if (ensureLayout) _host.PerformLayout();
                int bottom = 0;
                foreach (Control c in _host.Controls)
                    bottom = Math.Max(bottom, c.Bottom + c.Margin.Bottom);
                int need = _grip.Height + _host.Padding.Top + bottom + _host.Padding.Bottom;
                Rectangle area = Screen.FromPoint(new Point(Left + Width / 2, Top + Height / 2)).WorkingArea;
                int targetHeight = Math.Min(need, Math.Max(1, area.Height));
                bool wantScroll = _flyout || need > targetHeight;
                if (_host.AutoScroll != wantScroll) _host.AutoScroll = wantScroll;
                if (Height != targetHeight)
                {
                    Height = targetHeight;
                    PanelH = Height;
                    ApplyHandles();
                }
                if (_flyout) PositionGroupFlyout();
            }
            finally { _autoGrowing = false; }
        }

        void ToggleLayout()
        {
            if (HasSavedPosition) StorePanelBounds();
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int n = VisibleCount();
            int pad = ContentPadding(), cw = CellWidth(), ch = CellHeight();
            int margin = CellMargin() * 2;
            int w, h;

            if (n == 0)
            {
                w = MinimumWidth();
                h = _grip.Height + S(76) + 2 * pad;
            }
            else
            {
                int cols;
                if (n > 1 && LayoutColumns() > 1)
                {
                    cols = 1;
                }
                else
                {
                    int maxCols = Math.Max(1, (wa.Width - 2 * pad - S(10)) / (cw + margin));
                    cols = Math.Min(n, maxCols);
                }
                int rows = (n + cols - 1) / cols;
                h = _grip.Height + 2 * pad + rows * (ch + margin);
                w = 2 * pad + cols * cw + cols * margin + S(10);
                w = Math.Max(w, MinimumWidth());
            }

            w = Math.Max(1, Math.Min(w, wa.Width));
            h = Math.Max(1, Math.Min(h, wa.Height));
            PanelW = w;
            PanelH = h;
            if (HasSavedPosition)
            {
                PanelCX = Math.Max(wa.Left, Math.Min(PanelCX, wa.Right - w));
                PanelCY = Math.Max(wa.Top, Math.Min(PanelCY, wa.Bottom - h));
            }

            Position();
            Rebuild();
            AutoGrow();
            Position();
            Bounds = ClampToWorkingArea(Bounds, Screen.FromControl(this).WorkingArea);
            UpdateMargins();
            if (HasSavedPosition)
            {
                PanelCX = Left;
                PanelCY = Top;
            }
            PanelW = Width;
            PanelH = Height;
            Save();
        }

        string GetName(int index)
        {
            if (index < 0 || index >= _cfg.items.Count) return "";
            Entry en = _cfg.items[index];
            try
            {
                if (!string.IsNullOrEmpty(en.n)) return en.n;
                if (IsUrl(en.p))
                {
                    Uri u;
                    if (Uri.TryCreate(en.p, UriKind.Absolute, out u)) return u.Host;
                }
                if (IsShellPath(en.p))
                {
                    string shellName = GetShellDisplayName(en.p);
                    if (!string.IsNullOrEmpty(shellName)) return shellName;
                }
                return Path.GetFileName(en.p.TrimEnd('\\', '/'));
            }
            catch
            {
                return en.p ?? "";
            }
        }

        string GetShellDisplayName(string path)
        {
            string cached;
            if (_shellNames.TryGetValue(path, out cached))
                return string.IsNullOrEmpty(cached) ? null : cached;
            string result = null;
            IntPtr itemPointer;
            Guid itemId = IID_IShellItem;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref itemId, out itemPointer) == 0 &&
                itemPointer != IntPtr.Zero)
            {
                try
                {
                    IShellItem item = (IShellItem)Marshal.GetObjectForIUnknown(itemPointer);
                    try
                    {
                        IntPtr namePointer;
                        if (item.GetDisplayName(SIGDN_NORMALDISPLAY, out namePointer) == 0 &&
                            namePointer != IntPtr.Zero)
                        {
                            try { result = Marshal.PtrToStringUni(namePointer); }
                            finally { CoTaskMemFree(namePointer); }
                        }
                    }
                    finally { Marshal.ReleaseComObject(item); }
                }
                catch { }
                finally { Marshal.Release(itemPointer); }
            }
            if (!string.IsNullOrEmpty(result)) _shellNames[path] = result;
            else _shellNames[path] = "";
            return result;
        }

        string GetShellPropertyString(string path, PROPERTYKEY key)
        {
            Guid storeId = IID_IPropertyStore;
            IPropertyStore store;
            if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0, ref storeId, out store) != 0 ||
                store == null) return null;
            try
            {
                PROPVARIANT value;
                if (store.GetValue(ref key, out value) != 0) return null;
                try
                {
                    if (value.vt == VT_LPWSTR && value.pointerValue != IntPtr.Zero)
                        return Marshal.PtrToStringUni(value.pointerValue);
                    return null;
                }
                finally { PropVariantClear(ref value); }
            }
            catch { return null; }
            finally { Marshal.ReleaseComObject(store); }
        }

        void StartRename(int index)
        {
            if (index < 0 || index >= _cfg.items.Count) return;
            Control cell = null;
            foreach (Control c in _host.Controls)
                if (c.Tag is int && (int)c.Tag == index) { cell = c; break; }
            if (cell == null) return;

            TextBox tb = new TextBox();
            tb.Text = GetName(index);
            tb.ForeColor = _pal.Text;
            tb.BackColor = _pal.Cell;
            tb.Font = new Font("Microsoft YaHei UI", 9.5f * _s);
            if (_pathTip != null) _pathTip.SetToolTip(tb, _cfg.items[index].p);
            tb.Bounds = new Rectangle(S(4), cell.Height - S(26), cell.Width - S(8), S(18));
            tb.BorderStyle = BorderStyle.FixedSingle;
            bool done = false;
            TextBox box = tb;
            EventHandler commit = delegate
            {
                if (done) return;
                done = true;
                string v = box.Text.Trim();
                Entry en = _cfg.items[index];
                en.n = string.IsNullOrEmpty(v) ? null : v;
                Save(); Rebuild();
            };
            tb.KeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; commit(null, null); }
                else if (e.KeyCode == Keys.Escape) { e.Handled = true; e.SuppressKeyPress = true; done = true; Rebuild(); }
            };
            tb.Leave += commit;
            cell.Controls.Add(tb);
            tb.BringToFront();
            tb.Focus();
            tb.SelectAll();
        }

        void Position()
        {
            if (_flyout)
            {
                PositionGroupFlyout();
                return;
            }
            int n = VisibleCount();
            int pad = ContentPadding(), cw = CellWidth(), ch = CellHeight();
            int margin = CellMargin() * 2;

            int contentW, contentH;
            if (n == 0) { contentW = MinimumWidth() - 2 * pad; contentH = S(76); }
            else
            {
                int cols = Math.Min(Math.Max(n, 2), 2);
                int rows = (n + cols - 1) / cols;
                contentW = cols * cw + cols * margin;
                contentH = rows * ch + rows * margin;
            }

            Rectangle wa = PanelWorkingArea();
            int twoColumnWidth = 2 * ContentPadding() + 2 * CellWidth() + 3 * CellMargin() + S(14);
            bool migrateLegacy = _legacyLayout && n > 1 && PanelW > 0;
            int w = PanelW > 0 ? PanelW : Math.Max(MinimumWidth(), contentW + 2 * pad + S(10));
            int h = PanelH > 0 && !migrateLegacy ? PanelH : _grip.Height + contentH + 2 * pad;
            w = Math.Max(w, MinimumWidth());
            if (migrateLegacy) w = Math.Max(w, twoColumnWidth);
            if (_densityMigration)
            {
                int oldCols = Math.Max(1, (w - 2 * pad + margin) / (cw + margin));
                if (oldCols <= 1) w = MinimumWidth();
                else if (n > 1 && w > twoColumnWidth) w = twoColumnWidth;
                int cols = Math.Max(1, (w - 2 * pad + margin) / (cw + margin));
                int rows = (Math.Max(n, 1) + cols - 1) / cols;
                h = _grip.Height + 2 * pad + rows * (ch + margin);
            }
            h = Math.Max(h, _grip.Height + CellHeight() + 2 * pad);
            w = Math.Max(1, Math.Min(w, Math.Max(1, wa.Width)));
            h = Math.Max(1, Math.Min(h, Math.Max(1, wa.Height)));

            int x, y;
            if (HasSavedPosition) { x = PanelCX; y = PanelCY; }
            else if (PanelEdge == "right") { x = wa.Right - w; y = wa.Top + (wa.Height - h) / 2; }
            else if (PanelEdge == "left") { x = wa.Left; y = wa.Top + (wa.Height - h) / 2; }
            else if (PanelEdge == "top") { x = wa.Left + (wa.Width - w) / 2; y = wa.Top; }
            else { x = wa.Left + (wa.Width - w) / 2; y = wa.Bottom - h; }
            Bounds = ClampToWorkingArea(new Rectangle(x, y, w, h), wa);
            PanelW = Width;
            PanelH = Height;
            if (HasSavedPosition)
            {
                PanelCX = Left;
                PanelCY = Top;
            }
            if (_legacyLayout || _densityMigration)
            {
                _legacyLayout = false;
                _densityMigration = false;
                Save();
            }
        }

        void PositionGroupFlyout()
        {
            int n = VisibleCount();
            int pad = ContentPadding(), cw = CellWidth(), ch = CellHeight();
            int margin = CellMargin() * 2;
            int columns = Math.Min(Math.Max(n, 1), 3);
            int rows = Math.Max(1, (n + columns - 1) / columns);
            int width = 2 * pad + columns * cw + columns * margin + S(8);
            width = Math.Max(MinimumWidth(), width);
            int height = _grip.Height + 2 * pad + rows * (ch + margin);
            if (n == 0) height = _grip.Height + 2 * pad + S(76);

            Point anchorPoint = _flyoutAnchor != null && !_flyoutAnchor.IsDisposed
                ? _flyoutAnchor.PointToScreen(new Point(_flyoutAnchor.Width, _flyoutAnchor.Height / 2))
                : Cursor.Position;
            Rectangle screen = Screen.FromPoint(anchorPoint).WorkingArea;
            int inset = Math.Min(S(8), Math.Max(0, Math.Min(screen.Width, screen.Height) / 4));
            width = Math.Min(width, Math.Max(1, screen.Width - 2 * inset));
            height = Math.Min(height, Math.Max(1, screen.Height - 2 * inset));
            int x = _flyoutAnchor != null ? anchorPoint.X - width : anchorPoint.X - width + S(24);
            int y = anchorPoint.Y - S(6);
            if (_flyoutAnchor != null && x < screen.Left) x = anchorPoint.X + S(6);
            x = Math.Max(screen.Left + inset, Math.Min(x, screen.Right - width - inset));
            y = Math.Max(screen.Top + inset, Math.Min(y, screen.Bottom - height - inset));
            Bounds = ClampToWorkingArea(new Rectangle(x, y, Math.Max(1, width), Math.Max(1, height)), screen);
            UpdateMargins();
            _host.PerformLayout();
            _layoutColumns = LayoutColumns();
            _horizontal = _layoutColumns > 1;
        }

        void ApplyRegion()
        {
            if (_dwmRounded || ClientSize.Width < 2 || ClientSize.Height < 2) return;
            Region old = Region;
            using (GraphicsPath p = RoundPath(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), S(14)))
                Region = new Region(p);
            if (old != null) old.Dispose();
        }

        void SetEdge(string edge)
        {
            PanelEdge = edge;
            PanelCX = -1; PanelCY = -1; PanelW = 0; PanelH = 0;
            Save(); Rebuild(); Position(); AutoGrow();
        }

        // ---------- 拖放 ----------

        internal static bool HasExternalDropData(IDataObject data)
        {
            return data != null && (data.GetDataPresent(ShellIdListFormat, false) ||
                data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(DataFormats.Text, false) ||
                data.GetDataPresent(DataFormats.UnicodeText, false) ||
                data.GetDataPresent(UrlDropFormat, false) || data.GetDataPresent(UriListDropFormat, false) ||
                data.GetDataPresent(MozillaUrlDropFormat, false));
        }

        internal static DragDropEffects GetExternalDropEffect(IDataObject data, DragDropEffects allowed)
        {
            if (!HasExternalDropData(data)) return DragDropEffects.None;
            DragDropEffects supported = allowed & (DragDropEffects.Copy | DragDropEffects.Link);
            if ((supported & DragDropEffects.Copy) != DragDropEffects.None)
                return DragDropEffects.Copy;
            if ((supported & DragDropEffects.Link) != DragDropEffects.None)
                return DragDropEffects.Link;
            return DragDropEffects.None;
        }

        static string GetExternalDropText(IDataObject data)
        {
            if (data == null) return null;
            string[] formats = new string[] { UrlDropFormat, UriListDropFormat, MozillaUrlDropFormat,
                DataFormats.UnicodeText, DataFormats.Text };
            for (int i = 0; i < formats.Length; i++)
            {
                if (!data.GetDataPresent(formats[i], false)) continue;
                try
                {
                    string text = ConvertDropText(data.GetData(formats[i], false));
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
                catch { }
            }
            return null;
        }

        static string ConvertDropText(object raw)
        {
            if (raw == null) return null;
            string text = raw as string;
            if (text != null) return text;
            byte[] bytes = raw as byte[];
            if (bytes == null && raw is MemoryStream)
            {
                using (MemoryStream ms = (MemoryStream)raw)
                {
                    ms.Position = 0;
                    using (MemoryStream copy = new MemoryStream())
                    {
                        ms.CopyTo(copy);
                        bytes = copy.ToArray();
                    }
                }
            }
            else if (bytes == null && raw is Stream)
            {
                using (Stream source = (Stream)raw)
                using (MemoryStream copy = new MemoryStream())
                {
                    source.Position = 0;
                    source.CopyTo(copy);
                    bytes = copy.ToArray();
                }
            }
            if (bytes == null) return Convert.ToString(raw);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0');
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                text = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            else text = Encoding.UTF8.GetString(bytes);
            return text.TrimEnd('\0');
        }

        string[] GetShellDropPaths(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(ShellIdListFormat, false)) return new string[0];
            try
            {
                object raw = data.GetData(ShellIdListFormat, false);
                byte[] bytes = raw as byte[];
                if (bytes == null && raw is MemoryStream)
                {
                    using (MemoryStream ms = (MemoryStream)raw)
                    {
                        ms.Position = 0;
                        using (MemoryStream copy = new MemoryStream())
                        {
                            ms.CopyTo(copy);
                            bytes = copy.ToArray();
                        }
                    }
                }
                else if (bytes == null && raw is Stream)
                {
                    using (Stream source = (Stream)raw)
                    using (MemoryStream copy = new MemoryStream())
                    {
                        source.Position = 0;
                        source.CopyTo(copy);
                        bytes = copy.ToArray();
                    }
                }
                else if (raw is string[]) return (string[])raw;
                return ParseShellIdList(bytes);
            }
            catch (Exception ex)
            {
                LogInfo("Shell IDList drop could not be read: " + ex.GetType().Name);
                return new string[0];
            }
        }

        internal static string[] ParseShellIdList(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 4) return new string[0];
            int count = BitConverter.ToInt32(bytes, 0);
            if (count < 0 || count > 1024) return new string[0];
            int headerLength = (count + 2) * 4;
            if (headerLength > bytes.Length) return new string[0];
            int parentOffset = BitConverter.ToInt32(bytes, 4);
            if (parentOffset < headerLength || !ValidPidlOffset(bytes, parentOffset)) return new string[0];
            List<string> paths = new List<string>();
            if (count == 0)
            {
                AppendShellPath(paths, ResolveShellPidl(bytes, parentOffset, -1));
                return paths.ToArray();
            }
            for (int i = 0; i < count; i++)
            {
                int childOffset = BitConverter.ToInt32(bytes, 8 + i * 4);
                if (childOffset < headerLength || !ValidPidlOffset(bytes, childOffset)) continue;
                string path = ResolveShellPidl(bytes, parentOffset, childOffset);
                AppendShellPath(paths, path);
            }
            return paths.ToArray();
        }

        static bool ValidPidlOffset(byte[] bytes, int offset)
        {
            return offset >= 0 && offset + 2 <= bytes.Length && PidlLength(bytes, offset) > 0;
        }

        static int PidlLength(byte[] bytes, int offset)
        {
            int total = 0;
            while (offset + 2 <= bytes.Length)
            {
                int size = BitConverter.ToUInt16(bytes, offset);
                if (size == 0) return total + 2;
                if (size < 2 || offset + size > bytes.Length) return -1;
                offset += size;
                total += size;
            }
            return -1;
        }

        static string ResolveShellPidl(byte[] bytes, int parentOffset, int childOffset)
        {
            int parentLength = PidlLength(bytes, parentOffset);
            if (parentLength <= 0) return null;
            int childLength = childOffset >= 0 ? PidlLength(bytes, childOffset) : 0;
            if (childOffset >= 0 && childLength <= 0) return null;
            int prefixLength = childOffset >= 0 ? parentLength - 2 : parentLength;
            byte[] full = new byte[prefixLength + childLength];
            Buffer.BlockCopy(bytes, parentOffset, full, 0, prefixLength);
            if (childLength > 0) Buffer.BlockCopy(bytes, childOffset, full, prefixLength, childLength);
            IntPtr pidl = Marshal.AllocHGlobal(full.Length);
            try
            {
                Marshal.Copy(full, 0, pidl, full.Length);
                StringBuilder name = new StringBuilder(32768);
                if (SHGetPathFromIDList(pidl, name) && name.Length > 0) return name.ToString();
                string parsingPath = GetShellParsingPath(full, 0);
                if (!string.IsNullOrEmpty(parsingPath)) return parsingPath;
                name.Length = 0;
                if (SHGetNameFromIDList(pidl, SIGDN_FILESYSPATH, name) == 0 && name.Length > 0 &&
                    (File.Exists(name.ToString()) || Directory.Exists(name.ToString()) || IsShellPath(name.ToString())))
                    return name.ToString();
                name.Length = 0;
                if (SHGetNameFromIDList(pidl, SIGDN_DESKTOPABSOLUTEPARSING, name) == 0 && name.Length > 0 &&
                    (File.Exists(name.ToString()) || Directory.Exists(name.ToString()) || IsShellPath(name.ToString())))
                    return name.ToString();
            }
            finally { Marshal.FreeHGlobal(pidl); }
            return null;
        }

        static string GetShellParsingPath(byte[] bytes, int depth)
        {
            if (bytes == null || bytes.Length < 2 || PidlLength(bytes, 0) != bytes.Length || depth > 32)
                return null;
            IntPtr pidl = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, pidl, bytes.Length);
                return GetShellParsingName(pidl, bytes, depth);
            }
            finally { Marshal.FreeHGlobal(pidl); }
        }

        static string GetShellParsingName(IntPtr pidl, byte[] bytes, int depth)
        {
            Guid shellFolderId = new Guid("000214E6-0000-0000-C000-000000000046");
            IShellFolder folder;
            IntPtr child;
            if (SHBindToParent(pidl, ref shellFolderId, out folder, out child) != 0 || folder == null)
                return null;
            try
            {
                STRRET value;
                if (folder.GetDisplayNameOf(child, SIGDN_DESKTOPABSOLUTEPARSING, out value) != 0)
                    return null;
                StringBuilder buffer = new StringBuilder(32768);
                int converted = StrRetToBuf(ref value, child, buffer, 32768);
                if (converted != 0 || buffer.Length == 0) return null;
                string name = buffer.ToString();
                if (IsAbsoluteDropName(name)) return NormalizeShellParsingPath(name);
                int childOffset = (int)(child.ToInt64() - pidl.ToInt64());
                if (childOffset <= 0 || childOffset + 2 > bytes.Length) return null;
                byte[] parent = new byte[childOffset + 2];
                Buffer.BlockCopy(bytes, 0, parent, 0, childOffset);
                string parentPath = GetShellParsingPath(parent, depth + 1);
                if (string.IsNullOrEmpty(parentPath)) return null;
                return NormalizeShellParsingPath(parentPath.TrimEnd('\\') + "\\" + name);
            }
            finally { Marshal.ReleaseComObject(folder); }
        }

        static bool IsAbsoluteDropName(string name)
        {
            return !string.IsNullOrEmpty(name) && (Path.IsPathRooted(name) || IsUrl(name) ||
                IsShellPath(name) || File.Exists(name) || Directory.Exists(name));
        }

        static string NormalizeShellParsingPath(string path)
        {
            const string appsFolder = "::{4234D49B-0245-4DF3-B780-3893943456E1}";
            if (string.Equals(path, appsFolder, StringComparison.OrdinalIgnoreCase))
                return "shell:AppsFolder";
            if (path.StartsWith(appsFolder + "\\", StringComparison.OrdinalIgnoreCase))
                return "shell:AppsFolder\\" + path.Substring(appsFolder.Length + 1);
            return path;
        }

        static void AppendShellPath(List<string> paths, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            path = path.Trim().Trim('"');
            if (path.Length == 0) return;
            if (!File.Exists(path) && !Directory.Exists(path) && !IsUrl(path) && !IsShellPath(path)) return;
            for (int i = 0; i < paths.Count; i++)
                if (string.Equals(paths[i], path, StringComparison.OrdinalIgnoreCase)) return;
            paths.Add(path);
        }

        internal static bool IsShellPath(string path)
        {
            return !string.IsNullOrEmpty(path) &&
                (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith("::{", StringComparison.Ordinal));
        }

        void LogExternalDropFormats(IDataObject data, DragDropEffects allowed)
        {
            if (data == null) return;
            try
            {
                string formats = string.Join("|", data.GetFormats()) + "|allowed=" + allowed;
                if (formats == _lastExternalDropFormats) return;
                _lastExternalDropFormats = formats;
                LogInfo("external formats=" + formats);
            }
            catch { }
        }

        void AttachDrop(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragOver += OnDragOver;
            c.DragDrop += OnDragDrop;
            c.DragLeave += OnDragLeave;
        }

        int DragIndexFromData(IDataObject data)
        {
            if (data != null && data.GetDataPresent(InternalDragIndexFormat))
            {
                try { return Convert.ToInt32(data.GetData(InternalDragIndexFormat)); }
                catch { return -1; }
            }
            return -1;
        }

        void OnDragEnter(object sender, DragEventArgs e)
        {
            _lastDragLineCell = null;
            _lastDragLinePath = null;
            _lastDragLineZone = 0;
            if (e.Data != null && e.Data.GetDataPresent(InternalGroupFormat))
            {
                e.Effect = DragDropEffects.Move;
                UpdateGroupDragLine(sender as Control, Convert.ToString(e.Data.GetData(InternalGroupFormat)));
            }
            else if (e.Data != null && e.Data.GetDataPresent(InternalDragFormat))
            {
                e.Effect = DragDropEffects.Move;
                string path = Convert.ToString(e.Data.GetData(InternalDragFormat));
                if (!_cellDragActive) _previewDragPath = path;
                UpdateDragLine(sender as Control, path, DragIndexFromData(e.Data));
            }
            else
            {
                LogExternalDropFormats(e.Data, e.AllowedEffect);
                e.Effect = GetExternalDropEffect(e.Data, e.AllowedEffect);
            }
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(InternalGroupFormat))
            {
                e.Effect = DragDropEffects.Move;
                UpdateGroupDragLine(sender as Control, Convert.ToString(e.Data.GetData(InternalGroupFormat)));
            }
            else if (e.Data != null && e.Data.GetDataPresent(InternalDragFormat))
            {
                e.Effect = DragDropEffects.Move;
                string path = Convert.ToString(e.Data.GetData(InternalDragFormat));
                if (!_cellDragActive) _previewDragPath = path;
                UpdateDragLine(sender as Control, path, DragIndexFromData(e.Data));
            }
            else
            {
                e.Effect = GetExternalDropEffect(e.Data, e.AllowedEffect);
                if (e.Effect != DragDropEffects.None)
                {
                    Control cell = FindDropCell(sender as Control);
                    if (cell != null && (cell.Tag is string ||
                        (cell.Tag is int && (int)cell.Tag >= 0)))
                        ShowGroupDropHint(cell);
                    else
                        ClearDragLine();
                }
            }
        }

        void OnDragLeave(object sender, EventArgs e)
        {
            if (_cellDragActive) return;
            _previewDragPath = null;
            ClearDragLine();
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            LogInfo("DragDrop over=" + (sender == null ? "null" : sender.GetType().Name));
            LogExternalDropFormats(e.Data, e.AllowedEffect);
            int added = 0;
            List<string> externalPaths = new List<string>();
            List<string> processedPaths = new List<string>();
            try
            {
                if (e.Data != null && e.Data.GetDataPresent(InternalGroupFormat))
                {
                    bool movedGroup = ReorderGroupAtInsertionLine(
                        Convert.ToString(e.Data.GetData(InternalGroupFormat)));
                    ClearDragLine();
                    LogInfo("group moved=" + movedGroup + " total=" + _cfg.items.Count);
                    return;
                }
                if (e.Data != null && e.Data.GetDataPresent(InternalDragFormat))
                {
                    string path = Convert.ToString(e.Data.GetData(InternalDragFormat));
                    int dragIndex = -1;
                    if (e.Data.GetDataPresent(InternalDragIndexFormat))
                    {
                        try { dragIndex = Convert.ToInt32(e.Data.GetData(InternalDragIndexFormat)); }
                        catch { dragIndex = -1; }
                    }
                    bool moved = ReorderDraggedEntry(path, new Point(e.X, e.Y), sender as Control, dragIndex);
                    _previewDragPath = null;
                    ClearDragLine();
                    LogInfo("internal moved=" + moved + " total=" + _cfg.items.Count);
                    return;
                }
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    try
                    {
                        string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                        if (files != null)
                            for (int i = 0; i < files.Length; i++)
                            {
                                externalPaths.Add(files[i]);
                                if (!ProcessedThisDrop(processedPaths, files[i]))
                                {
                                    added += Add(files[i]);
                                    processedPaths.Add(files[i]);
                                }
                            }
                    }
                    catch (Exception ex) { LogInfo("FileDrop could not be read: " + ex.GetType().Name); }
                }
                if (e.Data != null && e.Data.GetDataPresent(ShellIdListFormat, false))
                {
                    string[] shellPaths = GetShellDropPaths(e.Data);
                    if (shellPaths != null)
                        for (int i = 0; i < shellPaths.Length; i++)
                        {
                            externalPaths.Add(shellPaths[i]);
                            if (!ProcessedThisDrop(processedPaths, shellPaths[i]))
                            {
                                added += Add(shellPaths[i]);
                                processedPaths.Add(shellPaths[i]);
                            }
                        }
                }
                else if (added == 0)
                {
                    string txt = GetExternalDropText(e.Data);
                    if (txt != null)
                    {
                        string[] lines = txt.Replace("\r\n", "\n").Split('\n');
                        for (int i = 0; i < lines.Length; i++)
                        {
                            string line = lines[i].Trim();
                            if (line.Length == 0 || line[0] == '#') continue;
                            externalPaths.Add(line);
                            if (!ProcessedThisDrop(processedPaths, line))
                            {
                                added += Add(line);
                                processedPaths.Add(line);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { LogError("OnDragDrop", ex); }

            bool changed = false;
            Control dropCell = FindDropCell(sender as Control);
            if (dropCell != null && externalPaths.Count > 0)
            {
                if (dropCell.Tag is string)
                {
                    string groupId = (string)dropCell.Tag;
                    for (int i = _cfg.items.Count - added; i < _cfg.items.Count; i++)
                    {
                        Entry en = _cfg.items[i];
                        if (!string.Equals(en.g ?? "", groupId, StringComparison.OrdinalIgnoreCase))
                        {
                            en.g = groupId;
                            changed = true;
                        }
                    }
                    if (added == 0)
                    {
                        for (int i = 0; i < externalPaths.Count; i++)
                        {
                            int idx = FindEntry(externalPaths[i]);
                            if (idx < 0) continue;
                            Entry en = _cfg.items[idx];
                            if (!string.Equals(en.g ?? "", groupId, StringComparison.OrdinalIgnoreCase))
                            {
                                en.g = groupId;
                                changed = true;
                            }
                        }
                    }
                }
                else if (dropCell.Tag is int && (int)dropCell.Tag >= 0 && (int)dropCell.Tag < _cfg.items.Count)
                {
                    int targetIndex = (int)dropCell.Tag;
                    List<int> members = new List<int>();
                    if (added > 0)
                    {
                        for (int i = _cfg.items.Count - added; i < _cfg.items.Count; i++)
                            if (i != targetIndex && !members.Contains(i)) members.Add(i);
                    }
                    else
                    {
                        for (int i = 0; i < externalPaths.Count; i++)
                        {
                            int idx = FindEntry(externalPaths[i]);
                            if (idx >= 0 && idx != targetIndex && !members.Contains(idx)) members.Add(idx);
                        }
                    }
                    if (members.Count > 0)
                    {
                        Entry targetEntry = _cfg.items[targetIndex];
                        string groupId = targetEntry.g;
                        if (string.IsNullOrEmpty(groupId))
                        {
                            Group group = new Group();
                            group.id = Guid.NewGuid().ToString("N");
                            group.name = GetName(targetIndex);
                            _cfg.groups.Add(group);
                            groupId = group.id;
                            targetEntry.g = groupId;
                        }
                        for (int i = 0; i < members.Count; i++)
                        {
                            Entry en = _cfg.items[members[i]];
                            if (!string.Equals(en.g ?? "", groupId, StringComparison.OrdinalIgnoreCase))
                                en.g = groupId;
                        }
                        changed = true;
                    }
                }
            }
            if (added > 0 || changed)
            {
                Save(); RefreshForms(); Position(); AutoGrow();
                LogInfo("added=" + added + " changed=" + changed + " total=" + _cfg.items.Count);
            }
        }

        int Add(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            string p = raw.Trim().Trim('"');
            if (p.Length == 0) return 0;
            if (!File.Exists(p) && !Directory.Exists(p) && !IsUrl(p) && !IsShellPath(p)) return 0;
            if (!_cfg.allowDuplicates)
                for (int i = 0; i < _cfg.items.Count; i++)
                    if (string.Equals(_cfg.items[i].p, p, StringComparison.OrdinalIgnoreCase)) return 0;
            Entry en = new Entry(); en.p = p; en.n = null;
            en.g = string.IsNullOrEmpty(_panel.groupId) ? null : _panel.groupId;
            _cfg.items.Add(en);
            return 1;
        }

        static bool IsUrl(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            Uri u;
            if (Uri.TryCreate(p, UriKind.Absolute, out u))
                return u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeFtp;
            return false;
        }

        // ---------- 动作 ----------

        void Open(string path)
        {
            CancelGroupMenu();
            try
            {
                if (IsUrl(path) || IsShellPath(path) || File.Exists(path) || Directory.Exists(path))
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                    return;
                }
                MessageBox.Show(this, L.T("NotFound") + path, "EdgePeek", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex) { LogError("Open", ex); }
        }

        void Reveal(string path)
        {
            try
            {
                if (File.Exists(path))
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
                else if (Directory.Exists(path))
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
            }
            catch (Exception ex) { LogError("Reveal", ex); }
        }

        // ---------- 图标（优先提取大尺寸系统图标，再按界面尺寸高质量缩放） ----------

        // 图标按最终显示尺寸预缩放并缓存：每帧从 32px 源图做 HighQualityBicubic 缩放开销很大，
        // 大面板滚动/整窗重绘时会成倍放大。这里只在首次绘制或 DPI 变化时缩放一次。
        Bitmap GetScaledIcon(string path, int size)
        {
            if (string.IsNullOrEmpty(path) || size <= 0) return null;
            string key = size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + path;
            Bitmap scaled;
            if (_scaledIcons.TryGetValue(key, out scaled) && scaled != null) return scaled;
            Bitmap source = GetIcon(path);
            if (source == null) return null;
            try
            {
                scaled = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, size, size),
                        0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
                }
                _scaledIcons[key] = scaled;
                return scaled;
            }
            catch
            {
                if (scaled != null) scaled.Dispose();
                return null;
            }
        }

        void ClearScaledIcons()
        {
            foreach (KeyValuePair<string, Bitmap> kv in _scaledIcons)
                if (kv.Value != null) kv.Value.Dispose();
            _scaledIcons.Clear();
        }

        Bitmap GetIcon(string path)
        {
            return GetIconCore(path, 0);
        }

        Bitmap GetIconCore(string path, int depth)
        {
            if (depth > 4) return null;
            if (_app != null)
            {
                Bitmap shared = _app.FindIcon(path);
                if (shared != null) return shared;
            }
            Bitmap cached;
            if (_icons.TryGetValue(path, out cached) && cached != null) return cached;

            Bitmap b = null;
            bool shellPath = IsShellPath(path);
            if (!IsUrl(path) && (File.Exists(path) || Directory.Exists(path) || shellPath))
            {
                IntPtr pidl = IntPtr.Zero;
                bool ownsPidl = false;
                if (shellPath)
                {
                    uint attributes;
                    ownsPidl = SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attributes) == 0 &&
                        pidl != IntPtr.Zero;
                }
                if (!shellPath || ownsPidl)
                {
                    try
                    {
                        uint[] flags = new uint[] { SHGFI_LARGEICON, SHGFI_JUMBOICON };
                        for (int i = 0; i < flags.Length && b == null; i++)
                        {
                            SHFILEINFO fi = new SHFILEINFO();
                            IntPtr h = shellPath
                                ? SHGetFileInfo(pidl, 0, ref fi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)),
                                    SHGFI_ICON | flags[i])
                                : SHGetFileInfo(path, 0, ref fi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)),
                                    SHGFI_ICON | flags[i]);
                            if (h != IntPtr.Zero && fi.hIcon != IntPtr.Zero)
                            {
                                try
                                {
                                    using (Icon ic = Icon.FromHandle(fi.hIcon))
                                    using (Bitmap source = ic.ToBitmap())
                                        b = (Bitmap)source.Clone();
                                }
                                catch { }
                                finally { DestroyIcon(fi.hIcon); }
                            }
                        }
                    }
                    finally { if (ownsPidl) CoTaskMemFree(pidl); }
                }
                if (b == null && shellPath) b = GetShellFallbackIcon(path, depth);
                if (b == null && !shellPath)
                {
                    try
                    {
                        using (Icon ic = Icon.ExtractAssociatedIcon(path))
                        {
                            if (ic != null)
                            {
                                using (Bitmap source = ic.ToBitmap())
                                    b = (Bitmap)source.Clone();
                            }
                        }
                    }
                    catch { }
                }
            }
            if (b == null)
            {
                if (IsUrl(path)) b = Globe();
                else
                {
                    using (Bitmap source = SystemIcons.Application.ToBitmap())
                        b = (Bitmap)source.Clone();
                }
            }
            if (_app != null) return _app.AddIcon(path, b);
            _icons[path] = b;
            return b;
        }

        Bitmap GetShellFallbackIcon(string path, int depth)
        {
            string packagePath = GetShellPropertyString(path, PKEY_PackageInstallPath);
            string logoPath = GetShellPropertyString(path, PKEY_Tile_SmallLogoPath);
            if (!string.IsNullOrEmpty(packagePath) && !string.IsNullOrEmpty(logoPath))
            {
                try
                {
                    string fullPath = Path.GetFullPath(Path.Combine(packagePath, logoPath));
                    if (File.Exists(fullPath))
                    {
                        using (Image source = Image.FromFile(fullPath))
                            return new Bitmap(source);
                    }
                }
                catch { }
            }
            string targetPath = GetShellPropertyString(path, PKEY_Link_TargetParsingPath);
            if (!string.IsNullOrEmpty(targetPath) && !IsShellPath(targetPath) && File.Exists(targetPath) &&
                !string.Equals(targetPath, path, StringComparison.OrdinalIgnoreCase))
                return GetIconCore(targetPath, depth + 1);
            return null;
        }

        Bitmap Globe()
        {
            Bitmap b = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(Color.FromArgb(120, 170, 215), 1.6f))
                {
                    g.DrawEllipse(p, 1, 1, 30, 30);
                    g.DrawEllipse(p, 10, 1, 12, 30);
                    g.DrawLine(p, 1, 16, 31, 16);
                    g.DrawLine(p, 4, 8, 28, 8);
                    g.DrawLine(p, 4, 24, 28, 24);
                }
            }
            return b;
        }

        // ---------- 菜单 ----------

        // 显式弹出共享右键菜单：先把菜单内容填好再 Show。
        // 关键：WinForms 若在 Opening 回调里才给菜单加项，首次/空菜单时可能干脆不显示，
        // 表现为「右键有时能开有时没反应」。因此统一在 Show 之前完成填充。
        void ShowCellContextMenu(Control cell, Point screenPoint)
        {
            if (cell == null || cell.IsDisposed || _sharedCellMenu == null) return;
            if (_sharedCellMenu.Visible) _sharedCellMenu.Close();
            _contextCell = cell;
            try
            {
                ClearMenuItems(_sharedCellMenu.Items);
                if (cell.Tag is int) PopulateCellMenu(_sharedCellMenu, (int)cell.Tag);
                else if (cell.Tag is string) PopulateGroupMenu(_sharedCellMenu, (string)cell.Tag);
                if (_sharedCellMenu.Items.Count == 0) return;
                _lastCellMenu = _sharedCellMenu;
                _sharedCellMenu.Show(screenPoint);
            }
            catch (Exception ex) { LogError("ShowCellMenu", ex); }
        }

        static Point SafeScreenPoint(Control c, Point local)
        {
            try { return c.PointToScreen(local); }
            catch { return Cursor.Position; }
        }

        void OnSharedCellMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            CancelGroupMenu();
            ContextMenuStrip menu = sender as ContextMenuStrip;
            if (menu == null) return;
            // 内容已在 ShowCellContextMenu 里填好；这里只做兜底校验，避免空菜单弹出。
            if (menu.Items.Count == 0) e.Cancel = true;
            else _lastCellMenu = menu;
        }

        static void ClearMenuItems(ToolStripItemCollection items)
        {
            while (items.Count > 0)
            {
                ToolStripItem item = items[0];
                items.RemoveAt(0);
                ToolStripMenuItem menuItem = item as ToolStripMenuItem;
                if (menuItem != null) ClearMenuItems(menuItem.DropDownItems);
                item.Dispose();
            }
        }

        ContextMenuStrip CellMenu(int index)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = MenuFont();
            PopulateCellMenu(menu, index);
            return menu;
        }

        void PopulateCellMenu(ContextMenuStrip menu, int index)
        {
            if (index < 0 || index >= _cfg.items.Count) return;
            string path = _cfg.items[index].p;
            int idx = index;
            menu.Items.Add(L.T("Open"), null, delegate { Open(path); });
            menu.Items.Add(L.T("Reveal"), null, delegate { Reveal(path); });
            menu.Items.Add(L.T("Rename"), null, delegate { StartRename(idx); });
            ToolStripMenuItem move = new ToolStripMenuItem(L.T("MoveToGroup"));
            ToolStripMenuItem ungrouped = new ToolStripMenuItem(L.T("Ungrouped"));
            ungrouped.Enabled = !string.IsNullOrEmpty(_cfg.items[idx].g);
            ungrouped.Click += delegate { MoveEntryAtIndex(idx, null, null); };
            move.DropDownItems.Add(ungrouped);
            for (int i = 0; i < _cfg.groups.Count; i++)
            {
                Group group = _cfg.groups[i];
                if (string.Equals(group.id, _cfg.items[idx].g, StringComparison.OrdinalIgnoreCase)) continue;
                string groupId = group.id;
                ToolStripMenuItem groupItem = new ToolStripMenuItem(group.name);
                groupItem.Click += delegate { MoveEntryAtIndex(idx, groupId, null); };
                move.DropDownItems.Add(groupItem);
            }
            menu.Items.Add(move);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("Remove"), null, delegate
            {
                if (idx >= 0 && idx < _cfg.items.Count) RequestRemove(idx);
            });
        }

        void CancelGroupMenu()
        {
            if (_groupMenuTimer != null)
            {
                _groupMenuTimer.Stop();
                _groupMenuTimer.Dispose();
                _groupMenuTimer = null;
            }
            _groupMenuCell = null;
            _groupMenuId = null;
        }

        void RunGroup(string groupId)
        {
            List<Entry> targets = new List<Entry>();
            for (int i = 0; i < _cfg.items.Count; i++)
            {
                Entry e = _cfg.items[i];
                if (string.Equals(e.g, groupId, StringComparison.OrdinalIgnoreCase))
                    targets.Add(e);
            }
            for (int i = 0; i < targets.Count; i++)
                Open(targets[i].p);
        }

        ContextMenuStrip GroupMenu(string groupId)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = MenuFont();
            PopulateGroupMenu(menu, groupId);
            return menu;
        }

        void PopulateGroupMenu(ContextMenuStrip menu, string groupId)
        {
            Group group = FindGroup(groupId);
            if (group == null) return;
            string id = group.id;
            menu.Items.Add(L.T("OpenGroup"), null, delegate { OpenGroupPanel(id, null); });
            menu.Items.Add(L.T("RunGroup"), null, delegate { RunGroup(id); });
            if (_app != null)
                menu.Items.Add(L.T("OpenIndependentGroup"), null, delegate { _app.OpenGroup(id); });
            menu.Items.Add(L.T("RenameGroup"), null, delegate
            {
                Control cell = null;
                for (int i = 0; i < _host.Controls.Count; i++)
                    if (string.Equals(_host.Controls[i].Tag as string, id, StringComparison.OrdinalIgnoreCase))
                    { cell = _host.Controls[i]; break; }
                StartGroupRename(cell, group);
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("DeleteGroup"), null, delegate { DeleteGroup(id); });
        }

        ToolStripMenuItem BuildPanelsMenu()
        {
            ToolStripMenuItem panels = new ToolStripMenuItem(L.T("Panels"));
            ToolStripMenuItem root = new ToolStripMenuItem(L.T("Ungrouped"));
            root.Click += delegate { OpenGroupPanel(null, null); };
            panels.DropDownItems.Add(root);
            for (int i = 0; i < _cfg.groups.Count; i++)
            {
                Group group = _cfg.groups[i];
                string groupId = group.id;
                ToolStripMenuItem item = new ToolStripMenuItem(group.name);
                item.Click += delegate { OpenGroupPanel(groupId, null); };
                panels.DropDownItems.Add(item);
            }
            if (_app != null)
            {
                panels.DropDownItems.Add(new ToolStripSeparator());
                panels.DropDownItems.Add(L.T("ShowAllPanels"), null, delegate { _app.ShowAll(); });
            }
            return panels;
        }

        void BuildCellMenu(int index, Point screenPos)
        {
            if (_lastCellMenu != null && !ReferenceEquals(_lastCellMenu, _sharedCellMenu) &&
                !_lastCellMenu.IsDisposed)
            {
                _lastCellMenu.Dispose();
                _lastCellMenu = null;
            }
            ContextMenuStrip menu = CellMenu(index);
            _lastCellMenu = menu;
            menu.Closed += delegate
            {
                // 不能在 Closed 里同步 Dispose：WinForms 仍在关闭流程中访问菜单句柄。
                // 菜单由下一次 BuildCellMenu 或窗体 Dispose 统一释放。
                if (ReferenceEquals(_lastCellMenu, menu)) _lastCellMenu = null;
            };
            menu.Show(screenPos);
        }

        internal ContextMenuStrip BuildTrayMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = MenuFont();
            menu.Items.Add(L.T("ShowPanel"), null, delegate
            {
                if (_app != null) _app.ShowAll();
                else RestoreFromTray();
            });
            menu.Items.Add(BuildPanelsMenu());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("ExitApp"), null, delegate { RequestClose(); });
            return menu;
        }

        void SetLanguage(string language)
        {
            _cfg.language = language == "en-US" || language == "fr-FR" || language == "ru-RU"
                ? language : "zh-CN";
            L.SetLanguage(_cfg.language);
            Save();
            if (_app != null) _app.RefreshSharedSettings();
            else ApplyLanguage();
        }

        void ApplyLanguage()
        {
            ContextMenuStrip oldFormMenu = _menu;
            _menu = BuildFormMenu();
            ContextMenuStrip = _menu;
            if (oldFormMenu != null) oldFormMenu.Dispose();

            if (_tray != null)
            {
                ContextMenuStrip oldTrayMenu = _tray.ContextMenuStrip;
                _tray.ContextMenuStrip = BuildTrayMenu();
                if (oldTrayMenu != null) oldTrayMenu.Dispose();
            }
            Rebuild();
        }

        ContextMenuStrip BuildFormMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Font = MenuFont();
            ToolStripMenuItem edge = new ToolStripMenuItem(L.T("EdgePosition"));
            edge.DropDownItems.Add(L.T("Right"), null, delegate { SetEdge("right"); }).Tag = "right";
            edge.DropDownItems.Add(L.T("Left"), null, delegate { SetEdge("left"); }).Tag = "left";
            edge.DropDownItems.Add(L.T("Top"), null, delegate { SetEdge("top"); }).Tag = "top";
            edge.DropDownItems.Add(L.T("Bottom"), null, delegate { SetEdge("bottom"); }).Tag = "bottom";
            m.Items.Add(edge);

            ToolStripMenuItem pin = new ToolStripMenuItem(L.T("PinTop"));
            pin.CheckOnClick = true;
            pin.CheckedChanged += delegate
            {
                PanelPinned = pin.Checked; TopMost = PanelPinned || _desktopTopMost;
                Save();
                _pin.Visible = true;
                _pin.Invalidate();
                if (PanelPinned) { BringToFront(); Activate(); }
            };
            m.Items.Add(pin);
            m.Items.Add(BuildPanelsMenu());

            ToolStripMenuItem opacity = new ToolStripMenuItem(L.T("Opacity"));
            int[] opacityValues = new int[] { 100, 98, 95, 92, 90, 85, 80, 75, 70, 65 };
            for (int i = 0; i < opacityValues.Length; i++)
            {
                int value = opacityValues[i];
                ToolStripMenuItem item = new ToolStripMenuItem(value == 100 ? L.T("Opaque") : value + "%");
                item.Tag = value;
                item.Click += delegate { SetOpacity(value); };
                opacity.DropDownItems.Add(item);
            }
            m.Items.Add(opacity);

            ToolStripMenuItem skin = new ToolStripMenuItem(L.T("Skin"));
            ToolStripMenuItem darkSkin = new ToolStripMenuItem(L.T("DarkGray"));
            darkSkin.Checked = _cfg.theme == "dark-gray";
            darkSkin.Tag = "dark-gray";
            darkSkin.Click += delegate { SetTheme("dark-gray"); };
            ToolStripMenuItem lightSkin = new ToolStripMenuItem(L.T("LightGray"));
            lightSkin.Checked = _cfg.theme == "light-gray";
            lightSkin.Tag = "light-gray";
            lightSkin.Click += delegate { SetTheme("light-gray"); };
            ToolStripMenuItem oceanDarkSkin = new ToolStripMenuItem(L.T("OceanDark"));
            oceanDarkSkin.Checked = _cfg.theme == "ocean-dark";
            oceanDarkSkin.Tag = "ocean-dark";
            oceanDarkSkin.Click += delegate { SetTheme("ocean-dark"); };
            ToolStripMenuItem oceanLightSkin = new ToolStripMenuItem(L.T("OceanLight"));
            oceanLightSkin.Checked = _cfg.theme == "ocean-light";
            oceanLightSkin.Tag = "ocean-light";
            oceanLightSkin.Click += delegate { SetTheme("ocean-light"); };
            skin.DropDownItems.Add(darkSkin);
            skin.DropDownItems.Add(lightSkin);
            skin.DropDownItems.Add(oceanDarkSkin);
            skin.DropDownItems.Add(oceanLightSkin);
            m.Items.Add(skin);

            ToolStripMenuItem auto = new ToolStripMenuItem(L.T("AutoStart"));
            auto.CheckOnClick = true;
            auto.CheckedChanged += delegate { _cfg.auto = auto.Checked; Save(); ApplyAuto(); };
            m.Items.Add(auto);

            ToolStripMenuItem badges = new ToolStripMenuItem(L.T("ShowDeleteBadges"));
            badges.CheckOnClick = true;
            badges.Checked = _cfg.showDeleteBadges;
            badges.CheckedChanged += delegate
            {
                _cfg.showDeleteBadges = badges.Checked;
                Save();
                RefreshForms();
            };
            m.Items.Add(badges);

            ToolStripMenuItem duplicates = new ToolStripMenuItem(L.T("AllowDuplicates"));
            duplicates.CheckOnClick = true;
            duplicates.Checked = _cfg.allowDuplicates;
            duplicates.CheckedChanged += delegate
            {
                _cfg.allowDuplicates = duplicates.Checked;
                Save();
            };
            m.Items.Add(duplicates);

            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem clear = new ToolStripMenuItem(L.T("ClearAll"));
            clear.Click += delegate
            {
                if (_cfg.items.Count == 0) return;
                if (MessageBox.Show(this, L.T("ClearConfirm"), "EdgePeek",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                { _cfg.items.Clear(); Save(); RefreshForms(); }
            };
            m.Items.Add(clear);

            ToolStripMenuItem language = new ToolStripMenuItem(L.T("Language"));
            ToolStripMenuItem chinese = new ToolStripMenuItem(L.T("Chinese"));
            chinese.Checked = _cfg.language == "zh-CN";
            chinese.Click += delegate { SetLanguage("zh-CN"); };
            ToolStripMenuItem english = new ToolStripMenuItem(L.T("English"));
            english.Checked = _cfg.language == "en-US";
            english.Click += delegate { SetLanguage("en-US"); };
            ToolStripMenuItem french = new ToolStripMenuItem(L.T("French"));
            french.Checked = _cfg.language == "fr-FR";
            french.Click += delegate { SetLanguage("fr-FR"); };
            ToolStripMenuItem russian = new ToolStripMenuItem(L.T("Russian"));
            russian.Checked = _cfg.language == "ru-RU";
            russian.Click += delegate { SetLanguage("ru-RU"); };
            language.DropDownItems.Add(chinese);
            language.DropDownItems.Add(english);
            language.DropDownItems.Add(french);
            language.DropDownItems.Add(russian);
            m.Items.Add(language);

            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(L.T("ExitApp"), null, delegate { RequestClose(); });

            m.Opening += delegate
            {
                pin.Checked = PanelPinned;
                auto.Checked = _cfg.auto;
                badges.Checked = _cfg.showDeleteBadges;
                foreach (ToolStripMenuItem item in opacity.DropDownItems)
                    item.Checked = (int)item.Tag == _cfg.opacity;
                foreach (ToolStripMenuItem item in skin.DropDownItems)
                    item.Checked = (string)item.Tag == _cfg.theme;
                foreach (ToolStripMenuItem it in edge.DropDownItems)
                    it.Checked = (string)it.Tag == PanelEdge;
            };
            return m;
        }

        // ---------- 日志 ----------

        void LogInfo(string msg)
        {
            AppendLog(_dir, "drag.log", DateTime.Now.ToString("HH:mm:ss") + " " + msg);
        }

        void LogError(string where, Exception ex)
        {
            LogError(where, ex, _dir);
        }

        static void LogError(string where, Exception ex, string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                using (StreamWriter w = File.AppendText(Path.Combine(dir, "error.log")))
                {
                    w.WriteLine("===== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + where + "] =====");
                    w.WriteLine(ex == null ? "<null>" : ex.ToString());
                }
            }
            catch { }
        }

        static void AppendLog(string dir, string name, string msg)
        {
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, name);
                try
                {
                    FileInfo info = new FileInfo(path);
                    if (info.Exists && info.Length > 2 * 1024 * 1024)
                    {
                        string old = path + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(path, old);
                    }
                }
                catch { }
                using (StreamWriter w = File.AppendText(path))
                    w.WriteLine(msg);
            }
            catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_app != null) _app.RemoveForm(this);
            if (_tray != null)
            {
                if (_tray.ContextMenuStrip != null) _tray.ContextMenuStrip.Dispose();
                _tray.Dispose();
            }
            foreach (KeyValuePair<string, Bitmap> kv in _icons)
                if (kv.Value != null) kv.Value.Dispose();
            _icons.Clear();
            _shellNames.Clear();
            base.OnFormClosed(e);
        }

        static string InstanceMutexName(string dir)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(dir.TrimEnd('\\', '/').ToUpperInvariant()));
                return @"Local\EdgePeek-" + BitConverter.ToString(hash).Replace("-", "");
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            EnableDpiAwareness();

            string dir = args.Length == 2 && string.Equals(args[0], "--data-dir", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFullPath(args[1])
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EdgePeek");
            System.Threading.Mutex instance = null;
            bool ownsInstance = false;
            try
            {
                instance = new System.Threading.Mutex(false, InstanceMutexName(dir));
                try { ownsInstance = instance.WaitOne(0, false); }
                catch (System.Threading.AbandonedMutexException) { ownsInstance = true; }
            }
            catch { }
            if (!ownsInstance)
            {
                if (instance != null) instance.Dispose();
                return;
            }
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate (object sender, System.Threading.ThreadExceptionEventArgs e)
                { LogError("UI线程", e.Exception, dir); };
                AppDomain.CurrentDomain.UnhandledException += delegate (object sender, System.UnhandledExceptionEventArgs e)
                { LogError("AppDomain", e.ExceptionObject as Exception, dir); };

                PeekForm first = new PeekForm(dir);
                AppRuntime runtime = new AppRuntime(first, dir);
                runtime.Start();
                Application.Run(runtime);
            }
            finally
            {
                if (instance != null)
                {
                    if (ownsInstance) instance.ReleaseMutex();
                    instance.Dispose();
                }
            }
        }
    }
}
