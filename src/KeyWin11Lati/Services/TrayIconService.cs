using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using WinForms = System.Windows.Forms;

namespace KeyWin11Lati.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ToolStripMenuItem _autoShowItem;
    private readonly WinForms.ToolStripMenuItem _floatingTriggerItem;
    private readonly WinForms.ToolStripMenuItem _replaceDefaultItem;
    private readonly WinForms.ToolStripMenuItem _autoStartItem;
    private readonly Icon _trayIcon;

    public event Action? ToggleKeyboardRequested;
    public event Action<bool>? AutoShowToggled;
    public event Action<bool>? FloatingTriggerToggled;
    public event Action<bool>? ReplaceDefaultToggled;
    public event Action<bool>? AutoStartToggled;
    public event Action? ResetPositionRequested;
    public event Action? ExitRequested;

    public TrayIconService(
        bool autoShowEnabled,
        bool floatingTriggerEnabled,
        bool replaceDefaultEnabled,
        bool autoStartEnabled)
    {
        _trayIcon = CreateKeyboardIcon();

        var menu = new WinForms.ContextMenuStrip();

        var toggleItem = new WinForms.ToolStripMenuItem("Hiện / Ẩn bàn phím (87 phím)");
        toggleItem.Font = new Font(toggleItem.Font, FontStyle.Bold);
        toggleItem.Click += (_, _) => ToggleKeyboardRequested?.Invoke();

        _autoShowItem = new WinForms.ToolStripMenuItem("Tự bật khi chạm ô nhập liệu")
        {
            CheckOnClick = true,
            Checked = autoShowEnabled
        };
        _autoShowItem.Click += (_, _) => AutoShowToggled?.Invoke(_autoShowItem.Checked);

        _floatingTriggerItem = new WinForms.ToolStripMenuItem("Hiện nút nổi mở nhanh")
        {
            CheckOnClick = true,
            Checked = floatingTriggerEnabled
        };
        _floatingTriggerItem.Click += (_, _) => FloatingTriggerToggled?.Invoke(_floatingTriggerItem.Checked);

        _replaceDefaultItem = new WinForms.ToolStripMenuItem("Tắt Touch Keyboard mặc định Win 11")
        {
            CheckOnClick = true,
            Checked = replaceDefaultEnabled
        };
        _replaceDefaultItem.Click += (_, _) => ReplaceDefaultToggled?.Invoke(_replaceDefaultItem.Checked);

        _autoStartItem = new WinForms.ToolStripMenuItem("Khởi động cùng Windows")
        {
            CheckOnClick = true,
            Checked = autoStartEnabled
        };
        _autoStartItem.Click += (_, _) => AutoStartToggled?.Invoke(_autoStartItem.Checked);

        var resetItem = new WinForms.ToolStripMenuItem("Đặt lại vị trí & kích thước");
        resetItem.Click += (_, _) => ResetPositionRequested?.Invoke();

        var exitItem = new WinForms.ToolStripMenuItem("Thoát KeyWin11 Lati");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(toggleItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_autoShowItem);
        menu.Items.Add(_floatingTriggerItem);
        menu.Items.Add(_replaceDefaultItem);
        menu.Items.Add(_autoStartItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(resetItem);
        menu.Items.Add(exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = "KeyWin11 Lati — Bàn phím ảo 87 phím",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                ToggleKeyboardRequested?.Invoke();
            }
        };
    }

    public void SyncStates(bool autoShow, bool floatingTrigger, bool replaceDefault, bool autoStart)
    {
        _autoShowItem.Checked = autoShow;
        _floatingTriggerItem.Checked = floatingTrigger;
        _replaceDefaultItem.Checked = replaceDefault;
        _autoStartItem.Checked = autoStart;
    }

    internal static Icon CreateKeyboardIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(255, 0, 120, 212));
        using var keyBrush = new SolidBrush(Color.White);
        using var path = RoundedRect(new Rectangle(2, 6, 28, 20), 4);
        g.FillPath(bgBrush, path);

        // Draw miniature keycap grid
        for (int row = 0; row < 2; row++)
        {
            for (int col = 0; col < 5; col++)
            {
                g.FillRectangle(keyBrush, 5 + col * 4 + col, 10 + row * 5, 3, 3);
            }
        }

        // Miniature spacebar
        g.FillRectangle(keyBrush, 8, 20, 16, 3);

        return CreateIconFromBitmap(bmp);
    }

    private static Icon CreateIconFromBitmap(Bitmap bitmap)
    {
        using var pngStream = new MemoryStream();
        bitmap.Save(pngStream, ImageFormat.Png);
        var pngBytes = pngStream.ToArray();

        using var icoStream = new MemoryStream();
        using var writer = new BinaryWriter(icoStream);
        // ICO header (6 bytes)
        writer.Write((short)0); // Reserved
        writer.Write((short)1); // Type: Icon
        writer.Write((short)1); // Count: 1 image
        // Image directory entry (16 bytes)
        writer.Write((byte)(bitmap.Width >= 256 ? 0 : bitmap.Width));
        writer.Write((byte)(bitmap.Height >= 256 ? 0 : bitmap.Height));
        writer.Write((byte)0);  // Palette
        writer.Write((byte)0);  // Reserved
        writer.Write((short)1); // Color planes
        writer.Write((short)32); // Bits per pixel
        writer.Write(pngBytes.Length); // Image size
        writer.Write(6 + 16); // Offset to image data
        writer.Write(pngBytes);
        writer.Flush();

        icoStream.Position = 0;
        return new Icon(icoStream);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}
