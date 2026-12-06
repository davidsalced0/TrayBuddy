using ClaudeTray.Core.Ipc;

namespace ClaudeTray.Core.Tests.Ipc;

public sealed class HookDeploymentTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ClaudeTrayTests-" + Guid.NewGuid().ToString("N"));

    public HookDeploymentTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private string PathOf(string name) => Path.Combine(_dir, name);

    [Fact]
    public void The_bundled_copy_is_in_a_hook_folder_beside_the_app() =>
        Assert.Equal(Path.Combine(@"C:\Apps\ClaudeTray", "hook", "ClaudeTray.Hook.exe"), HookDeployment.BundledPath(@"C:\Apps\ClaudeTray"));

    [Fact]
    public void Without_a_bundled_copy_nothing_happens()
    {
        var target = PathOf("deployed\\ClaudeTray.Hook.exe");
        Assert.Equal(HookDeployResult.NoBundledCopy, HookDeployment.Deploy(PathOf("missing.exe"), target));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void A_missing_target_is_created_with_its_folder()
    {
        var source = PathOf("bundled.exe");
        File.WriteAllBytes(source, [1, 2, 3]);
        var target = PathOf("deployed\\hook\\ClaudeTray.Hook.exe");

        Assert.Equal(HookDeployResult.Copied, HookDeployment.Deploy(source, target));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(target));
    }

    [Fact]
    public void The_same_file_is_not_copied_again()
    {
        var source = PathOf("bundled.exe");
        var target = PathOf("deployed.exe");
        File.WriteAllBytes(source, [1, 2, 3]);
        File.WriteAllBytes(target, [1, 2, 3]);

        Assert.Equal(HookDeployResult.AlreadyCurrent, HookDeployment.Deploy(source, target));
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 4 })] // same length, other content
    [InlineData(new byte[] { 1, 2 })]
    public void A_different_file_is_replaced(byte[] old)
    {
        var source = PathOf("bundled.exe");
        var target = PathOf("deployed.exe");
        File.WriteAllBytes(source, [1, 2, 3]);
        File.WriteAllBytes(target, old);

        Assert.Equal(HookDeployResult.Copied, HookDeployment.Deploy(source, target));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(target));
    }

    [Fact]
    public void A_locked_target_is_retried_until_it_is_free()
    {
        var source = PathOf("bundled.exe");
        var target = PathOf("deployed.exe");
        File.WriteAllBytes(source, [1, 2, 3]);
        File.WriteAllBytes(target, [9]);

        var locked = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
        var waits = 0;
        var result = HookDeployment.Deploy(source, target, _ =>
        {
            if (++waits == 3)
            {
                locked.Dispose();
            }
        });

        Assert.Equal(HookDeployResult.Copied, result);
        Assert.Equal(3, waits);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(target));
    }

    [Fact]
    public void A_target_that_stays_locked_gives_up()
    {
        var source = PathOf("bundled.exe");
        var target = PathOf("deployed.exe");
        File.WriteAllBytes(source, [1, 2, 3]);
        File.WriteAllBytes(target, [9]);

        using var locked = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
        var waits = 0;
        Assert.ThrowsAny<IOException>(() => HookDeployment.Deploy(source, target, _ => waits++));
        Assert.Equal(19, waits);
    }
}
