using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class ContentLocalizationTests
    {
        [Fact]
        public void ContentKeysResolveInBothCultures()
        {
            try
            {
                L.UseCulture("zh-CN");
                Assert.NotEmpty(L.Content.Search.NoResults);
                Assert.NotEmpty(L.Content.SourceDisabled);
                Assert.NotEmpty(L.Content.CurseForge.KeyMissing);
                Assert.NotEmpty(L.Content.Pack.Invalid);
                Assert.NotEmpty(L.Content.Pack.TargetMissing);
                Assert.NotEmpty(L.Content.Pack.GameMissing);
                Assert.NotEmpty(L.Content.Pack.LoaderMissing);
                Assert.NotEmpty(L.Content.Pack.PathUnsafe);
                Assert.NotEmpty(L.Content.Pack.NoDownloadUrl);
                Assert.NotEmpty(L.Content.Pack.StageExtract);
                Assert.NotEmpty(L.Content.Pack.StageResolve);
                Assert.NotEmpty(L.Content.Pack.StageDownload);
                Assert.NotEmpty(L.Content.DownloadFailed);
                Assert.NotEmpty(L.Content.Export.Done);
                Assert.NotEmpty(L.Content.Datapack.Invalid);
                Assert.NotEmpty(L.Content.Mod.Duplicate);
                Assert.Equal("正式版", L.ContentUi.TypeRelease);
                Assert.Equal("测试版", L.ContentUi.TypeBeta);
                Assert.Equal("早期测试版", L.ContentUi.TypeAlpha);
                Assert.Equal("未知版本", L.ContentUi.UnknownVersion);

                L.UseCulture("en-US");
                Assert.NotEmpty(L.Content.Search.NoResults);
                Assert.NotEmpty(L.Content.CurseForge.KeyMissing);
                Assert.NotEmpty(L.Content.Pack.Invalid);
                Assert.NotEmpty(L.Content.DownloadFailed);
                Assert.NotEmpty(L.Content.Export.Done);
                Assert.NotEmpty(L.Content.Datapack.Invalid);
                Assert.NotEmpty(L.Content.Mod.Duplicate);
                Assert.Equal("Release", L.ContentUi.TypeRelease);
                Assert.Equal("Beta", L.ContentUi.TypeBeta);
                Assert.Equal("Alpha", L.ContentUi.TypeAlpha);
                Assert.Equal("Unknown version", L.ContentUi.UnknownVersion);
            }
            finally
            {
                L.UseCulture(L.FallbackCulture);
            }
        }
    }
}
