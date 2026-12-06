using ClaudeTray.Core.Settings;

namespace ClaudeTray.Core.Tests.Settings;

public sealed class StartupEntryTests
{
    private const string Exe = @"C:\Users\me\AppData\Local\Programs\ClaudeTray\ClaudeTray.exe";

    [Fact]
    public void The_command_is_the_quoted_full_path() =>
        Assert.Equal($"\"{Exe}\"", StartupEntry.CommandFor(Exe));

    [Theory]
    [InlineData("\"" + Exe + "\"")]
    [InlineData("\"" + Exe + "\" --minimized")]
    [InlineData("  \"" + Exe + "\"  ")]
    [InlineData(Exe)]
    [InlineData(Exe + " --minimized")]
    [InlineData(@"c:\users\ME\appdata\local\programs\claudetray\CLAUDETRAY.EXE")]
    public void A_run_value_that_starts_this_executable_counts(string value) =>
        Assert.True(StartupEntry.StartsExecutable(value, Exe));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"")]
    [InlineData("\"\"")]
    [InlineData(@"""C:\old build\ClaudeTray.exe""")]
    [InlineData(@"C:\Users\me\AppData\Local\Programs\ClaudeTray\ClaudeTray.exe.bak")]
    [InlineData(@"""C:\Windows\notepad.exe"" ""C:\Users\me\AppData\Local\Programs\ClaudeTray\ClaudeTray.exe""")]
    public void A_run_value_that_starts_something_else_does_not(string? value) =>
        Assert.False(StartupEntry.StartsExecutable(value, Exe));

    [Fact]
    public void An_unquoted_path_with_spaces_is_read_up_to_the_exe() =>
        Assert.True(StartupEntry.StartsExecutable(@"C:\My Apps\ClaudeTray.exe --x", @"C:\My Apps\ClaudeTray.exe"));

    [Theory]
    [InlineData(null, true)]
    [InlineData(new byte[0], true)]
    [InlineData(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 6, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 3, 0, 0, 0, 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x01 }, false)]
    [InlineData(new byte[] { 7 }, false)]
    public void Task_manager_can_turn_the_entry_off(byte[]? approved, bool expected) =>
        Assert.Equal(expected, StartupEntry.IsApproved(approved));

    [Fact]
    public void Enabled_needs_both_the_run_value_and_the_approval()
    {
        var command = StartupEntry.CommandFor(Exe);
        Assert.True(StartupEntry.IsEnabled(command, null, Exe));
        Assert.False(StartupEntry.IsEnabled(command, [3, 0, 0, 0], Exe));
        Assert.False(StartupEntry.IsEnabled(null, null, Exe));
    }
}
