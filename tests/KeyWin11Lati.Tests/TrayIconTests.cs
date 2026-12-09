using KeyWin11Lati.Services;
using Xunit;

namespace KeyWin11Lati.Tests;

public sealed class TrayIconTests
{
    [Fact]
    public void CreateKeyboardIcon_ProducesValid32x32Icon()
    {
        using var icon = TrayIconService.CreateKeyboardIcon();
        Assert.NotNull(icon);
        Assert.Equal(32, icon.Width);
        Assert.Equal(32, icon.Height);
        Assert.NotEqual(IntPtr.Zero, icon.Handle);
    }
}
