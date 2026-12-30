namespace Core.Launcher.Tests;

/// <summary>Not a check: pictures of the first start, the wardrobe and the pet. As <see cref="PagePictures"/>, only with CORE_PICTURES, and alone.</summary>
public sealed class CoreyPictures
{
    [Fact]
    public void DrawTheFirstStartAndTheWardrobe() => PagePictures.Draw((window, model, target) =>
    {
        WelcomePictures.Write(window, model, target);
        WelcomePictures.WriteWardrobe(window, model, target);
    });
}
