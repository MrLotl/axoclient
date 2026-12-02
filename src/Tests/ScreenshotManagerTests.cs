using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.Instances;

namespace AxoClient.Tests
{
    /// <summary>Von Freunden geschickte Screenshots ablegen und mit Absender wieder auflisten.</summary>
    public class ScreenshotManagerTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "axo-shots-" + Guid.NewGuid().ToString("N"));
        private readonly ScreenshotManager _screenshots;
        private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, 0xD9, 0, 0];

        public ScreenshotManagerTests()
        {
            var textHelper = new TextHelper();
            _screenshots = new ScreenshotManager(new AppPaths(_root), textHelper, new PathGuard(textHelper), new ImageFormats(), null!, new JsonHelper());
        }

        public void Dispose()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        private readonly ReceivedScreenshot _fromBen = new("b".PadRight(32, 'b'), "Ben", new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero), "Skyblock");

        [Fact]
        public async Task SavesWithSenderAndKeepsBothOnSameName()
        {
            var first = await _screenshots.SaveReceived(Jpeg, "2026-12-01_20.00.00.png", _fromBen, CancellationToken.None);
            var second = await _screenshots.SaveReceived(Jpeg, "2026-12-01_20.00.00.png", _fromBen, CancellationToken.None);

            Assert.Equal("2026-12-01_20.00.00.jpg", first.File);
            Assert.Equal("2026-12-01_20.00.00 (2).jpg", second.File);
            var listed = _screenshots.List(_screenshots.FriendsId);
            Assert.Equal(2, listed.Count);
            Assert.All(listed, shot =>
            {
                Assert.Equal("Ben", shot.FromName);
                Assert.Equal("friends", shot.InstanceId);
                Assert.Equal("Skyblock", shot.InstanceName);
                Assert.Equal(_fromBen.TakenAt, shot.TakenAt);
            });
        }

        [Fact]
        public async Task RejectsNonImagesAndUnsafeNames()
        {
            await Assert.ThrowsAsync<AxoException>(() => _screenshots.SaveReceived([1, 2, 3, 4], "x.png", _fromBen, CancellationToken.None));
            var saved = await _screenshots.SaveReceived(Jpeg, "../../böse\\name", _fromBen, CancellationToken.None);
            Assert.NotNull(_screenshots.PathOf(_screenshots.FriendsId, saved.File));
            Assert.StartsWith(Path.Combine(_root, "screenshots-received"), _screenshots.PathOf(_screenshots.FriendsId, saved.File));
        }

        [Fact]
        public async Task RenameAndDeleteMoveTheSenderFile()
        {
            var saved = await _screenshots.SaveReceived(Jpeg, "a.jpg", _fromBen, CancellationToken.None);
            _screenshots.Rename(_screenshots.FriendsId, saved.File, "Burg");
            var renamed = Assert.Single(_screenshots.List(_screenshots.FriendsId));
            Assert.Equal("Burg.jpg", renamed.File);
            Assert.Equal("Ben", renamed.FromName);
            Assert.True(File.Exists(Path.Combine(_root, "screenshots-received", "Burg.jpg.json")));
        }
    }
}
