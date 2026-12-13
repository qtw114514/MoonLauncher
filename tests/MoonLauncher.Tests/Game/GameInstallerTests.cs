using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class GameInstallerTests : IDisposable
    {
        private const string VersionId = "1.20.1";
        private const string VersionJsonOfficial = "https://piston-meta.mojang.com/v1/packages/aaaa/1.20.1.json";
        private const string ClientOfficial = "https://piston-data.mojang.com/v1/packages/bbbb/client.jar";
        private const string LibOfficial = "https://libraries.minecraft.net/com/example/core/1.0/core-1.0.jar";
        private const string BlockedOfficial = "https://libraries.minecraft.net/com/example/blocked/1.0/blocked-1.0.jar";
        private const string IndexOfficial = "https://piston-data.mojang.com/v1/packages/cccc/index.json";

        private readonly string _gameDir;
        private readonly FakeHttpClient _http;
        private readonly RacingDownloader _downloader;
        private readonly Downloader _fileDownloader;
        private readonly string _versionJson;
        private readonly string _assetHash;

        public GameInstallerTests()
        {
            _gameDir = Path.Combine(Path.GetTempPath(), "ml-install-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_gameDir);
            _http = new FakeHttpClient();
            Dictionary<string, byte[]> blobs = _http.Blobs;

            byte[] jarBytes = Encoding.UTF8.GetBytes("client-jar");
            byte[] libBytes = Encoding.UTF8.GetBytes("library-jar");
            byte[] blockedBytes = Encoding.UTF8.GetBytes("never-downloaded");
            byte[] assetBytes = Encoding.UTF8.GetBytes("asset-data");
            _assetHash = FileHash.Sha1Hex(assetBytes);
            byte[] legacyNativeBytes = BuildNativeJar("legacy" + NativeExtension(), "sub/inner" + NativeExtension(), "META-INF/MANIFEST.MF");
            byte[] newStyleNativeBytes = BuildNativeJar("newstyle" + NativeExtension());

            string indexJson = "{\"objects\":{\"minecraft/sounds/a.ogg\":{\"hash\":\"" + _assetHash + "\",\"size\":" + assetBytes.Length + "}}}";
            byte[] indexBytes = Encoding.UTF8.GetBytes(indexJson);

            string osName = LaunchRules.CurrentOsName;
            string nativeClassifier = "natives-" + osName + "-${arch}";
            string nativeKey = nativeClassifier.Replace("${arch}", PlatformInfo.Is64Bit ? "64" : "32");
            string newStyleClassifier = "natives-" + (PlatformInfo.IsMac ? "macos" : osName)
                + (PlatformInfo.Arch == "arm64" ? "-arm64" : string.Empty);
            string nativeJarPath = "com/example/natives/1.0/natives-1.0-" + nativeKey + ".jar";
            string nativeOfficial = "https://libraries.minecraft.net/" + nativeJarPath;
            string newStylePath = "org/lwjgl/lwjgl/3.3.1/lwjgl-3.3.1-" + newStyleClassifier + ".jar";
            string newStyleOfficial = "https://libraries.minecraft.net/" + newStylePath;

            _versionJson = "{"
                + "\"id\":\"" + VersionId + "\",\"type\":\"release\","
                + "\"mainClass\":\"net.minecraft.client.main.Main\","
                + "\"javaVersion\":{\"component\":\"java-runtime-gamma\",\"majorVersion\":21},"
                + "\"downloads\":{\"client\":{\"url\":\"" + ClientOfficial + "\",\"sha1\":\"" + FileHash.Sha1Hex(jarBytes) + "\",\"size\":" + jarBytes.Length + "}},"
                + "\"libraries\":["
                + "{\"name\":\"com.example:core:1.0\",\"downloads\":{\"artifact\":{\"url\":\"" + LibOfficial + "\",\"path\":\"com/example/core/1.0/core-1.0.jar\",\"sha1\":\"" + FileHash.Sha1Hex(libBytes) + "\",\"size\":" + libBytes.Length + "}}},"
                + "{\"name\":\"com.example:blocked:1.0\",\"rules\":[{\"action\":\"allow\",\"os\":{\"name\":\"" + (PlatformInfo.IsWindows ? "osx" : "windows") + "\"}}],\"downloads\":{\"artifact\":{\"url\":\"" + BlockedOfficial + "\",\"path\":\"com/example/blocked/1.0/blocked-1.0.jar\",\"sha1\":\"" + FileHash.Sha1Hex(blockedBytes) + "\",\"size\":" + blockedBytes.Length + "}}},"
                + "{\"name\":\"com.example:natives:1.0\",\"natives\":{\"" + osName + "\":\"" + nativeClassifier + "\"},\"downloads\":{\"classifiers\":{\"" + nativeKey + "\":{\"url\":\"" + nativeOfficial + "\",\"path\":\"" + nativeJarPath + "\",\"sha1\":\"" + FileHash.Sha1Hex(legacyNativeBytes) + "\",\"size\":" + legacyNativeBytes.Length + "}}}},"
                + "{\"name\":\"org.lwjgl:lwjgl:3.3.1:" + newStyleClassifier + "\",\"downloads\":{\"artifact\":{\"url\":\"" + newStyleOfficial + "\",\"path\":\"" + newStylePath + "\",\"sha1\":\"" + FileHash.Sha1Hex(newStyleNativeBytes) + "\",\"size\":" + newStyleNativeBytes.Length + "}}}"
                + "],"
                + "\"assetIndex\":{\"id\":\"5\",\"url\":\"" + IndexOfficial + "\",\"sha1\":\"" + FileHash.Sha1Hex(indexBytes) + "\",\"size\":" + indexBytes.Length + "}"
                + "}";

            string manifestJson = "{\"versions\":[{\"id\":\"" + VersionId + "\",\"type\":\"release\",\"url\":\"" + VersionJsonOfficial + "\",\"sha1\":\"" + FileHash.Sha1Hex(Encoding.UTF8.GetBytes(_versionJson)) + "\"}]}";

            Seed("https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json", Encoding.UTF8.GetBytes(manifestJson));
            Seed("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json", Encoding.UTF8.GetBytes(manifestJson));
            _http.Texts["https://bmclapi2.bangbang93.com/v1/packages/aaaa/1.20.1.json"] = _versionJson;
            _http.Texts[VersionJsonOfficial] = _versionJson;
            Seed(Mirror(ClientOfficial), jarBytes);
            Seed(ClientOfficial, jarBytes);
            Seed(Mirror(LibOfficial), libBytes);
            Seed(LibOfficial, libBytes);
            Seed(Mirror(nativeOfficial), legacyNativeBytes);
            Seed(nativeOfficial, legacyNativeBytes);
            Seed(Mirror(newStyleOfficial), newStyleNativeBytes);
            Seed(newStyleOfficial, newStyleNativeBytes);
            Seed(Mirror(IndexOfficial), indexBytes);
            Seed(IndexOfficial, indexBytes);
            Seed("https://bmclapi2.bangbang93.com/assets/" + _assetHash.Substring(0, 2) + "/" + _assetHash, assetBytes);
            Seed("https://resources.download.minecraft.net/" + _assetHash.Substring(0, 2) + "/" + _assetHash, assetBytes);

            _downloader = new RacingDownloader((url, ct) =>
            {
                byte[] blob;
                return blobs.TryGetValue(url, out blob)
                    ? Task.FromResult<Stream>(new MemoryStream(blob))
                    : Task.FromException<Stream>(new System.Net.Http.HttpRequestException("no fake blob for " + url));
            });
            _fileDownloader = new Downloader(_http, null);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_gameDir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task InstallsFullVersionLayoutOffline()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            var progress = new List<InstallProgress>();
            var sink = new SynchronousProgress<InstallProgress>(p =>
            {
                lock (progress)
                {
                    progress.Add(p);
                }
            });

            await installer.InstallAsync(VersionId, sink, CancellationToken.None);

            string versionDir = Path.Combine(_gameDir, "versions", VersionId);
            Assert.Equal(_versionJson, File.ReadAllText(Path.Combine(versionDir, VersionId + ".json")));
            Assert.Equal("client-jar", File.ReadAllText(Path.Combine(versionDir, VersionId + ".jar")));
            Assert.Equal("library-jar", File.ReadAllText(Path.Combine(_gameDir, "libraries", "com", "example", "core", "1.0", "core-1.0.jar")));

            string nativesDir = Path.Combine(versionDir, "natives-" + LaunchRules.CurrentOsName);
            Assert.Equal("legacy" + NativeExtension(), File.ReadAllText(Path.Combine(nativesDir, "legacy" + NativeExtension())));
            Assert.Equal("sub/inner" + NativeExtension(), File.ReadAllText(Path.Combine(nativesDir, "inner" + NativeExtension())));
            Assert.Equal("newstyle" + NativeExtension(), File.ReadAllText(Path.Combine(nativesDir, "newstyle" + NativeExtension())));
            Assert.False(File.Exists(Path.Combine(nativesDir, "MANIFEST.MF")));

            Assert.True(File.Exists(Path.Combine(_gameDir, "assets", "indexes", "5.json")));
            string assetPath = Path.Combine(_gameDir, "assets", "objects", _assetHash.Substring(0, 2), _assetHash);
            Assert.Equal("asset-data", File.ReadAllText(assetPath));

            lock (_http.RequestedUrls)
            {
                Assert.DoesNotContain(_http.RequestedUrls, url => url.IndexOf("blocked", StringComparison.OrdinalIgnoreCase) >= 0);
            }

            Assert.NotEmpty(progress);
            Assert.Equal(1, progress[progress.Count - 1].Ratio);
            Assert.Contains(progress, p => p.Stage == L.Game.StageLibraries && p.TotalItems > 0);
            for (int i = 1; i < progress.Count; i++)
            {
                Assert.True(progress[i].Ratio >= progress[i - 1].Ratio);
            }
        }

        [Fact]
        public async Task ClientLibrariesAndAssetIndexDownloadInParallel()
        {
            _http.FirstRangeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _http.FirstRangeRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Task install = installer.InstallAsync(VersionId, null, CancellationToken.None);
            bool overlapped = false;
            try
            {
                Task started = await Task.WhenAny(_http.FirstRangeStarted.Task, install);
                if (started == install)
                {
                    await install;
                }

                for (int i = 0; i < 200; i++)
                {
                    lock (_http.RequestedUrls)
                    {
                        bool hasLibrary = _http.RequestedUrls.Contains("https://bmclapi2.bangbang93.com/maven/com/example/core/1.0/core-1.0.jar");
                        bool hasIndex = _http.RequestedUrls.Contains("https://bmclapi2.bangbang93.com/v1/packages/cccc/index.json");
                        if (hasLibrary && hasIndex)
                        {
                            overlapped = true;
                            break;
                        }
                    }

                    await Task.Delay(10);
                }
            }
            finally
            {
                _http.FirstRangeRelease.TrySetResult(true);
            }

            await install;
            Assert.True(overlapped);
        }

        [Fact]
        public async Task ParallelInstallersSerializeSameVersionAndReuseCompletion()
        {
            _http.FirstRangeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _http.FirstRangeRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var firstInstaller = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            var secondInstaller = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Task first = firstInstaller.InstallAsync(VersionId, null, CancellationToken.None);
            Task second = null;
            try
            {
                Task started = await Task.WhenAny(_http.FirstRangeStarted.Task, first);
                if (started == first)
                {
                    await first;
                }

                second = secondInstaller.InstallAsync(VersionId, null, CancellationToken.None);
                await Task.Delay(100);

                Assert.False(second.IsCompleted);
                lock (_http.RequestedUrls)
                {
                    int clientRequests = 0;
                    foreach (string url in _http.RequestedUrls)
                    {
                        if (url.EndsWith("/client.jar", StringComparison.OrdinalIgnoreCase))
                        {
                            clientRequests++;
                        }
                    }

                    Assert.Equal(1, clientRequests);
                }
            }
            finally
            {
                _http.FirstRangeRelease.TrySetResult(true);
            }

            await Task.WhenAll(first, second);

            string versionDir = Path.Combine(_gameDir, "versions", VersionId);
            Assert.True(File.Exists(Path.Combine(versionDir, ".moonlauncher-complete")));
            Assert.Equal("client-jar", File.ReadAllText(Path.Combine(versionDir, VersionId + ".jar")));
        }

        [Fact]
        public async Task SkipsFilesThatAlreadyMatch()
        {
            string libPath = Path.Combine(_gameDir, "libraries", "com", "example", "core", "1.0", "core-1.0.jar");
            Directory.CreateDirectory(Path.GetDirectoryName(libPath));
            File.WriteAllText(libPath, "library-jar");

            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);

            lock (_http.RequestedUrls)
            {
                Assert.DoesNotContain(_http.RequestedUrls, url => url.IndexOf("core-1.0.jar", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        [Fact]
        public async Task RedownloadsWhenExistingFileIsCorrupt()
        {
            string libPath = Path.Combine(_gameDir, "libraries", "com", "example", "core", "1.0", "core-1.0.jar");
            Directory.CreateDirectory(Path.GetDirectoryName(libPath));
            File.WriteAllText(libPath, "corrupted-content");

            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);

            Assert.Equal("library-jar", File.ReadAllText(libPath));
            lock (_http.RequestedUrls)
            {
                Assert.Contains(_http.RequestedUrls, url => url.IndexOf("core-1.0.jar", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        [Fact]
        public async Task RemovesHalfInstalledVersionDirectoryOnFailure()
        {
            _http.Blobs.Remove(Mirror(ClientOfficial));
            _http.Blobs.Remove(ClientOfficial);

            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await Assert.ThrowsAnyAsync<IOException>(() => installer.InstallAsync(VersionId, null, CancellationToken.None));

            Assert.False(Directory.Exists(Path.Combine(_gameDir, "versions", VersionId)));
        }

        [Fact]
        public async Task BadMirrorVersionJsonFallsBackToOfficial()
        {
            string manifestJson = "{\"versions\":[{\"id\":\"" + VersionId + "\",\"type\":\"release\",\"url\":\"" + VersionJsonOfficial + "\"}]}";
            _http.Blobs["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"] = Encoding.UTF8.GetBytes(manifestJson);
            _http.Texts["https://bmclapi2.bangbang93.com/v1/packages/aaaa/1.20.1.json"] = "not json";
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await installer.InstallAsync(VersionId, null, CancellationToken.None);

            Assert.Equal(_versionJson, File.ReadAllText(Path.Combine(_gameDir, "versions", VersionId, VersionId + ".json")));
        }

        [Fact]
        public async Task MirrorVersionJsonHashMismatchFallsBackToOfficial()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/v1/packages/aaaa/1.20.1.json"] = "{\"id\":\"tampered\"}";
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await installer.InstallAsync(VersionId, null, CancellationToken.None);

            Assert.Equal(_versionJson, File.ReadAllText(Path.Combine(_gameDir, "versions", VersionId, VersionId + ".json")));
        }

        [Fact]
        public async Task ReinstallRepairsDeletedAndSameLengthCorruptFilesEvenWithCompletionMarker()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);

            string jarPath = Path.Combine(_gameDir, "versions", VersionId, VersionId + ".jar");
            string libPath = Path.Combine(_gameDir, "libraries", "com", "example", "core", "1.0", "core-1.0.jar");
            File.Delete(jarPath);
            File.WriteAllText(libPath, "LIBRARY-JAR");
            Assert.Equal("library-jar".Length, new FileInfo(libPath).Length);

            await installer.InstallAsync(VersionId, null, CancellationToken.None);

            Assert.Equal("client-jar", File.ReadAllText(jarPath));
            Assert.Equal("library-jar", File.ReadAllText(libPath));
        }

        [Fact]
        public async Task RepairRestoresMissingBaseClientJarWhenChildJarExists()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);
            string childDir = Path.Combine(_gameDir, "versions", "child");
            Directory.CreateDirectory(childDir);
            File.WriteAllText(Path.Combine(childDir, "child.json"), "{\"id\":\"child\",\"inheritsFrom\":\"" + VersionId + "\"}");
            File.WriteAllText(Path.Combine(childDir, "child.jar"), "child-jar");
            string baseJar = Path.Combine(_gameDir, "versions", VersionId, VersionId + ".jar");
            File.Delete(baseJar);

            await installer.EnsureVersionFilesAsync(VersionInfo.Load(Path.Combine(_gameDir, "versions"), "child"), null, CancellationToken.None);

            Assert.Equal("client-jar", File.ReadAllText(baseJar));
        }

        [Fact]
        public async Task RepairKeepsNativesWhenCurrentPlatformMarkerMatches()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);
            string nativesDir = Path.Combine(_gameDir, "versions", VersionId, "natives-" + LaunchRules.CurrentOsName);
            string sentinel = Path.Combine(nativesDir, "keep-me.txt");
            File.WriteAllText(sentinel, "keep");

            await installer.EnsureVersionFilesAsync(VersionInfo.Load(Path.Combine(_gameDir, "versions"), VersionId), null, CancellationToken.None, false);

            Assert.Equal("keep", File.ReadAllText(sentinel));
        }

        [Fact]
        public async Task QuickRepairRestoresDeletedNativeWhenMarkerMatches()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);
            string nativesDir = Path.Combine(_gameDir, "versions", VersionId, "natives-" + LaunchRules.CurrentOsName);
            string nativePath = Path.Combine(nativesDir, "legacy" + NativeExtension());
            File.Delete(nativePath);

            await installer.EnsureVersionFilesAsync(
                VersionInfo.Load(Path.Combine(_gameDir, "versions"), VersionId), null, CancellationToken.None, false);

            Assert.Equal("legacy" + NativeExtension(), File.ReadAllText(nativePath));
        }

        [Fact]
        public async Task CompletedRepairSkipsSameLengthCorruptFiles()
        {
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);
            await service.InstallAsync(VersionLoader.Vanilla, VersionId, null, null, CancellationToken.None);
            string jarPath = Path.Combine(_gameDir, "versions", VersionId, VersionId + ".jar");
            string assetPath = Path.Combine(_gameDir, "assets", "objects", _assetHash.Substring(0, 2), _assetHash);
            File.WriteAllText(jarPath, "CLIENT-JAR");
            File.WriteAllText(assetPath, "ASSET-DATA");
            lock (_http.RequestedUrls)
            {
                _http.RequestedUrls.Clear();
            }

            await service.RepairVersionAsync(VersionId, null, CancellationToken.None);

            Assert.Equal("CLIENT-JAR", File.ReadAllText(jarPath));
            Assert.Equal("ASSET-DATA", File.ReadAllText(assetPath));
            lock (_http.RequestedUrls)
            {
                Assert.DoesNotContain(_http.RequestedUrls, url => url.IndexOf("client.jar", StringComparison.OrdinalIgnoreCase) >= 0);
                Assert.DoesNotContain(_http.RequestedUrls, url => url.IndexOf(_assetHash, StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task IncompleteRepairUsesDeepChecks(bool installingMarkerPresent)
        {
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);
            await service.InstallAsync(VersionLoader.Vanilla, VersionId, null, null, CancellationToken.None);
            string versionDir = Path.Combine(_gameDir, "versions", VersionId);
            string jarPath = Path.Combine(versionDir, VersionId + ".jar");
            string assetPath = Path.Combine(_gameDir, "assets", "objects", _assetHash.Substring(0, 2), _assetHash);
            File.WriteAllText(jarPath, "CLIENT-JAR");
            File.WriteAllText(assetPath, "ASSET-DATA");
            if (installingMarkerPresent)
            {
                File.WriteAllText(Path.Combine(versionDir, GameRepo.InstallingMarker), string.Empty);
            }
            else
            {
                File.Delete(Path.Combine(versionDir, GameRepo.CompletionMarker));
            }

            await service.RepairVersionAsync(VersionId, null, CancellationToken.None);

            Assert.Equal("client-jar", File.ReadAllText(jarPath));
            Assert.Equal("asset-data", File.ReadAllText(assetPath));
        }

        [Fact]
        public async Task CompletedChildRepairDeepChecksInstallingParentAndClearsItsMarkers()
        {
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);
            await service.InstallAsync(VersionLoader.Vanilla, VersionId, null, null, CancellationToken.None);
            string childDir = Path.Combine(_gameDir, "versions", "child");
            Directory.CreateDirectory(childDir);
            File.WriteAllText(Path.Combine(childDir, "child.json"), "{\"id\":\"child\",\"inheritsFrom\":\"" + VersionId + "\"}");
            File.WriteAllText(Path.Combine(childDir, GameRepo.CompletionMarker), string.Empty);
            string parentDir = Path.Combine(_gameDir, "versions", VersionId);
            string parentJar = Path.Combine(parentDir, VersionId + ".jar");
            string parentInstalling = Path.Combine(parentDir, GameRepo.InstallingMarker);
            File.WriteAllText(parentJar, "CLIENT-JAR");
            File.WriteAllText(parentInstalling, string.Empty);
            Assert.Equal("client-jar".Length, new FileInfo(parentJar).Length);

            await service.RepairVersionAsync("child", null, CancellationToken.None);

            Assert.Equal("client-jar", File.ReadAllText(parentJar));
            Assert.True(File.Exists(Path.Combine(parentDir, GameRepo.CompletionMarker)));
            Assert.False(File.Exists(parentInstalling));
        }

        [Fact]
        public async Task CompletedChildRepairDeepChecksParentMissingCompletionMarker()
        {
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);
            await service.InstallAsync(VersionLoader.Vanilla, VersionId, null, null, CancellationToken.None);
            string childDir = Path.Combine(_gameDir, "versions", "child");
            Directory.CreateDirectory(childDir);
            File.WriteAllText(Path.Combine(childDir, "child.json"), "{\"id\":\"child\",\"inheritsFrom\":\"" + VersionId + "\"}");
            File.WriteAllText(Path.Combine(childDir, GameRepo.CompletionMarker), string.Empty);
            string parentDir = Path.Combine(_gameDir, "versions", VersionId);
            string parentJar = Path.Combine(parentDir, VersionId + ".jar");
            File.WriteAllText(parentJar, "CLIENT-JAR");
            File.Delete(Path.Combine(parentDir, GameRepo.CompletionMarker));
            Assert.False(File.Exists(Path.Combine(parentDir, GameRepo.InstallingMarker)));
            Assert.Equal("client-jar".Length, new FileInfo(parentJar).Length);

            await service.RepairVersionAsync("child", null, CancellationToken.None);

            Assert.Equal("client-jar", File.ReadAllText(parentJar));
            Assert.True(File.Exists(Path.Combine(parentDir, GameRepo.CompletionMarker)));
        }

        [Fact]
        public async Task CompletedRepairRestoresMissingAsset()
        {
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);
            await service.InstallAsync(VersionLoader.Vanilla, VersionId, null, null, CancellationToken.None);
            string assetPath = Path.Combine(_gameDir, "assets", "objects", _assetHash.Substring(0, 2), _assetHash);
            File.Delete(assetPath);

            await service.RepairVersionAsync(VersionId, null, CancellationToken.None);

            Assert.Equal("asset-data", File.ReadAllText(assetPath));
        }

        [Fact]
        public async Task SuccessfulRepairWritesCompletionAndClearsInstallingMarker()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);
            string versionDir = Path.Combine(_gameDir, "versions", VersionId);
            string completion = Path.Combine(versionDir, GameRepo.CompletionMarker);
            string installing = Path.Combine(versionDir, GameRepo.InstallingMarker);
            File.Delete(completion);
            File.WriteAllText(installing, string.Empty);

            await installer.EnsureVersionFilesAsync(VersionInfo.Load(Path.Combine(_gameDir, "versions"), VersionId), null, CancellationToken.None);

            Assert.True(File.Exists(completion));
            Assert.False(File.Exists(installing));
        }

        [Fact]
        public async Task FailedRepairKeepsInstallingMarkerAndDoesNotComplete()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);
            string versionDir = Path.Combine(_gameDir, "versions", VersionId);
            string completion = Path.Combine(versionDir, GameRepo.CompletionMarker);
            string installing = Path.Combine(versionDir, GameRepo.InstallingMarker);
            File.Delete(completion);
            File.WriteAllText(installing, string.Empty);
            File.Delete(Path.Combine(versionDir, VersionId + ".jar"));
            _http.Blobs.Remove(ClientOfficial);
            _http.Blobs.Remove(Mirror(ClientOfficial));

            await Assert.ThrowsAnyAsync<IOException>(() => installer.EnsureVersionFilesAsync(
                VersionInfo.Load(Path.Combine(_gameDir, "versions"), VersionId), null, CancellationToken.None));

            Assert.True(File.Exists(installing));
            Assert.False(File.Exists(completion));
        }

        [Fact]
        public async Task LegacyAssetsAreMaterializedAndRestoredByRepair()
        {
            UseLegacyAssets("{\"minecraft/sounds/a.ogg\":{\"hash\":\"" + _assetHash + "\",\"size\":10}}");
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, null, CancellationToken.None);
            string virtualAsset = Path.Combine(_gameDir, "assets", "virtual", "legacy", "minecraft", "sounds", "a.ogg");
            Assert.Equal("asset-data", File.ReadAllText(virtualAsset));

            File.Delete(virtualAsset);
            await installer.EnsureVersionFilesAsync(
                VersionInfo.Load(Path.Combine(_gameDir, "versions"), VersionId), null, CancellationToken.None);

            Assert.Equal("asset-data", File.ReadAllText(virtualAsset));
        }

        [Fact]
        public async Task LegacyAssetNameCannotEscapeVirtualDirectory()
        {
            UseLegacyAssets("{\"../escape.txt\":{\"hash\":\"" + _assetHash + "\",\"size\":10}}");
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await Assert.ThrowsAsync<InvalidDataException>(() => installer.InstallAsync(VersionId, null, CancellationToken.None));

            Assert.False(File.Exists(Path.Combine(_gameDir, "assets", "virtual", "escape.txt")));
        }

        [Fact]
        public async Task CustomVersionIdCreatesVersionDirectoryWithMatchingId()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionId, "MySurvival", null, CancellationToken.None);

            string customDir = Path.Combine(_gameDir, "versions", "MySurvival");
            Assert.True(File.Exists(Path.Combine(customDir, "MySurvival.json")));
            Assert.True(File.Exists(Path.Combine(customDir, "MySurvival.jar")));
            Assert.Contains("\"id\":\"MySurvival\"", File.ReadAllText(Path.Combine(customDir, "MySurvival.json")));
        }

        [Fact]
        public async Task InstallServiceRejectsDeletingRunningVersionAndRepairsMissingFiles()
        {
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);
            await service.InstallAsync(VersionLoader.Vanilla, VersionId, null, null, CancellationToken.None);

            service.IsVersionRunning = id => string.Equals(id, VersionId, StringComparison.Ordinal);
            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteVersionAsync(VersionId));
            Assert.Equal(MoonLauncher.Core.Localization.L.Launch.InstanceRunning, ex.Message);
            Assert.True(Directory.Exists(Path.Combine(_gameDir, "versions", VersionId)));

            string libPath = Path.Combine(_gameDir, "libraries", "com", "example", "core", "1.0", "core-1.0.jar");
            File.Delete(libPath);
            await service.RepairVersionAsync(VersionId, null, CancellationToken.None);
            Assert.Equal("library-jar", File.ReadAllText(libPath));
        }

        [Fact]
        public async Task DeleteBaseVersionIsRejectedWhenDerivedVersionIsRunning()
        {
            string versionsDir = Path.Combine(_gameDir, "versions");
            string baseDir = Path.Combine(versionsDir, "base");
            string parentDir = Path.Combine(versionsDir, "parent");
            string childDir = Path.Combine(versionsDir, "child");
            Directory.CreateDirectory(baseDir);
            Directory.CreateDirectory(parentDir);
            Directory.CreateDirectory(childDir);
            File.WriteAllText(Path.Combine(baseDir, "base.json"), "{\"id\":\"base\",\"inheritsFrom\":\"parent\"}");
            File.WriteAllText(Path.Combine(parentDir, "parent.json"), "{\"id\":\"parent\",\"inheritsFrom\":\"base\"}");
            File.WriteAllText(Path.Combine(childDir, "child.json"), "{\"id\":\"child\",\"inheritsFrom\":\"parent\"}");
            File.WriteAllText(Path.Combine(baseDir, "base.jar"), "base");
            File.WriteAllText(Path.Combine(parentDir, "parent.jar"), "parent");
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null)
            {
                IsVersionRunning = id => id == "child",
            };

            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteVersionAsync("base"));

            Assert.Equal(L.Launch.InstanceRunning, error.Message);
            Assert.True(Directory.Exists(baseDir));
        }

        [Fact]
        public async Task RejectsVersionJsonWithMismatchedSha1()
        {
            string manifestJson = "{\"versions\":[{\"id\":\"" + VersionId + "\",\"type\":\"release\",\"url\":\"" + VersionJsonOfficial + "\",\"sha1\":\"0000000000000000000000000000000000000000\"}]}";
            _http.Blobs["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"] = Encoding.UTF8.GetBytes(manifestJson);

            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await Assert.ThrowsAsync<IOException>(() => installer.InstallAsync(VersionId, null, CancellationToken.None));
            Assert.False(Directory.Exists(Path.Combine(_gameDir, "versions", VersionId)));
        }

        [Fact]
        public async Task UnknownVersionIdThrowsLocalizedError()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(
                () => installer.InstallAsync("9.9.9-not-exist", null, CancellationToken.None));

            Assert.Equal(L.Game.VersionNotFound + " (9.9.9-not-exist)", error.Message);
        }

        [Fact]
        public async Task CustomVanillaVersionKeepsRealMinecraftVersion()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await installer.InstallAsync(VersionId, "MySurvival", null, CancellationToken.None);

            var json = MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(Path.Combine(_gameDir, "versions", "MySurvival", "MySurvival.json")));
            Assert.Equal(VersionId, json["moonlauncher:mcVersion"].AsString());
            Assert.Equal(VersionId, new GameRepo(_gameDir).ListInstalled().Find(v => v.Id == "MySurvival").McVersion);
        }

        [Fact]
        public async Task InstallServiceRejectsLoaderTargetMatchingVanilla()
        {
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                VersionLoader.Fabric, VersionId, null, VersionId, null, CancellationToken.None));

            Assert.False(Directory.Exists(Path.Combine(_gameDir, "versions", VersionId)));
        }

        [Fact]
        public async Task InstallServiceRejectsExistingExplicitCustomTarget()
        {
            string customDir = Path.Combine(_gameDir, "versions", "Existing");
            Directory.CreateDirectory(customDir);
            File.WriteAllText(Path.Combine(customDir, "Existing.json"), "{\"id\":\"Existing\"}");
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                VersionLoader.Vanilla, VersionId, null, "Existing", null, CancellationToken.None));

            Assert.Equal("{\"id\":\"Existing\"}", File.ReadAllText(Path.Combine(customDir, "Existing.json")));
        }

        [Theory]
        [InlineData("foo<>:\"/\\|?*bar", "foo---------bar")]
        [InlineData("a\u0001b", "a-b")]
        [InlineData("foo .", "foo")]
        [InlineData("CON", "_CON")]
        [InlineData("nul.txt", "_nul.txt")]
        [InlineData("COM1", "_COM1")]
        public void CustomVersionIdSanitizesPortableFileNames(string raw, string expected)
        {
            Assert.Equal(expected, InstallService.SanitizeCustomVersionId(raw));
        }

        [Fact]
        public async Task CheckpointPausesDownloadUntilReleased()
        {
            var installer = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir);
            var gate = new ManualResetEventSlim(false);
            Task install = Task.Run(() => installer.InstallAsync(VersionId, null, CancellationToken.None, () => gate.Wait()));

            // 暂停门挡住第一个下载请求，安装不可能完成
            await Task.Delay(500);
            Assert.False(install.IsCompleted);

            gate.Set();
            await install;
            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", VersionId, VersionId + ".jar")));
        }

        private void UseLegacyAssets(string objectsJson)
        {
            byte[] indexBytes = Encoding.UTF8.GetBytes("{\"objects\":" + objectsJson + "}");
            var version = MoonLauncher.Core.Json.JNode.Parse(_versionJson);
            MoonLauncher.Core.Json.JNode assetIndex = version["assetIndex"];
            assetIndex["id"] = MoonLauncher.Core.Json.JNode.CreateString("legacy");
            assetIndex["sha1"] = MoonLauncher.Core.Json.JNode.CreateString(FileHash.Sha1Hex(indexBytes));
            assetIndex["size"] = MoonLauncher.Core.Json.JNode.CreateNumber(indexBytes.Length);
            string legacyVersionJson = version.Serialize();
            string manifest = "{\"versions\":[{\"id\":\"" + VersionId + "\",\"type\":\"release\",\"url\":\""
                + VersionJsonOfficial + "\",\"sha1\":\"" + FileHash.Sha1Hex(Encoding.UTF8.GetBytes(legacyVersionJson)) + "\"}]}";
            _http.Texts[VersionJsonOfficial] = legacyVersionJson;
            _http.Texts["https://bmclapi2.bangbang93.com/v1/packages/aaaa/1.20.1.json"] = legacyVersionJson;
            Seed("https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json", Encoding.UTF8.GetBytes(manifest));
            Seed("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json", Encoding.UTF8.GetBytes(manifest));
            Seed(IndexOfficial, indexBytes);
            Seed(Mirror(IndexOfficial), indexBytes);
        }

        private void Seed(string url, byte[] bytes)
        {
            _http.Blobs[url] = bytes;
        }

        private static string Mirror(string officialUrl)
        {
            int schemeEnd = officialUrl.IndexOf("://", StringComparison.Ordinal);
            int pathStart = officialUrl.IndexOf('/', schemeEnd + 3);
            string path = officialUrl.Substring(pathStart);
            return officialUrl.IndexOf("libraries.minecraft.net", StringComparison.OrdinalIgnoreCase) >= 0
                ? "https://bmclapi2.bangbang93.com/maven" + path
                : "https://bmclapi2.bangbang93.com" + path;
        }

        private static string NativeExtension()
        {
            if (PlatformInfo.IsWindows)
            {
                return ".dll";
            }

            return PlatformInfo.IsMac ? ".dylib" : ".so";
        }

        private static byte[] BuildNativeJar(params string[] entries)
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    foreach (string name in entries)
                    {
                        ZipArchiveEntry entry = zip.CreateEntry(name);
                        using (var writer = new StreamWriter(entry.Open(), Encoding.UTF8))
                        {
                            writer.Write(name);
                        }
                    }
                }

                return stream.ToArray();
            }
        }

        private sealed class SynchronousProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;

            public SynchronousProgress(Action<T> handler)
            {
                _handler = handler;
            }

            public void Report(T value)
            {
                _handler(value);
            }
        }
    }
}
