namespace Core.Launcher.Tests;

/// <summary>Not a check: the first start's pictures. As <see cref="PagePictures"/>, only with CORE_PICTURES, and alone.</summary>
public sealed class CoreyPictures
{
    [Fact]
    public void DrawTheFirstStart() => PagePictures.Draw(Snapshots.WriteWelcome);
}
