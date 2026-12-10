using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Instances.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Instances;
using AxoClient.Content.Contract;
using AxoClient.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Tests
{
    public class SocialTests
    {
        private Task<ServiceNotification> notification(int id, bool read = false) => Task.FromResult<ServiceNotification>(new(id.ToString(), "capeReview", [], id, read));

        [Fact]
        public async Task BenachrichtigungenWerdenUeberNeustartsHinwegNurEinmalVerarbeitet()
        {
            var services = new TestServices();
            var manager = await services.Get<INotificationManager>();
            await manager.Load();

            var first = await manager.TakeUnprocessed("anna", [await notification(5, read: true), await notification(7)]);
            Assert.Equal(["7"], first.Select(item => item.Id));
            var second = await manager.TakeUnprocessed("anna", [await notification(9), await notification(8, read: true), await notification(7)]);
            Assert.Equal(["8", "9"], second.Select(item => item.Id));
            Assert.Single(await manager.TakeUnprocessed("ben", [await notification(3)]));

            await waitFor(() => File.Exists(services.Paths.NotificationsJson));
            await Task.Delay(200);
            var restarted = await new TestServices(services.Paths.Root).Get<INotificationManager>();
            await restarted.Load();
            Assert.Empty(await restarted.TakeUnprocessed("anna", [await notification(9), await notification(8)]));
        }

        [Fact]
        public async Task LokaleEintraegeUeberlebenDenNeustart()
        {
            var services = new TestServices();
            var manager = await services.Get<INotificationManager>();
            await manager.Load();
            await manager.Add("modUpdates", new TextRef("notifications.modUpdates", ("count", 2)), new() { ["instanceId"] = "abc" }, "modUpdates:abc");
            await manager.Add("chatMessage", new TextRef("notifications.chatMessage"), new() { ["chat"] = "x" }, "chat:x");
            await waitFor(() => File.Exists(services.Paths.NotificationsJson));
            await Task.Delay(300);

            var restarted = await new TestServices(services.Paths.Root).Get<INotificationManager>();
            await restarted.Load();
            Assert.Equal(2, restarted.All.Count);
            await restarted.RemoveByPrefix("chat:");
            Assert.Single(restarted.All);
            await restarted.RemoveForInstance("abc");
            Assert.Empty(restarted.All);
        }

        [Fact]
        public async Task WeltInfosZaehlenNurVomErwartetenGastgeber()
        {
            var channel = await new TestServices().Create<LiveChannel>();
            var host = new string('a', 32);
            var message = JsonSerializer.Serialize(new { type = "world", uuid = host, info = new { minecraft = "1.21" } });
            Assert.NotNull(await channel.worldOf(message, "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
            Assert.Null(await channel.worldOf(message, new string('b', 32)));
            Assert.Null(await channel.worldOf("{\"type\":\"emote\",\"uuid\":\"" + host + "\"}", host));
        }

        [Fact]
        public async Task RezeptEntferntNurWasDieVorigeFassungMitgebrachtHat()
        {
            var services = new TestServices();
            var instances = await services.Get<IInstanceManager>();
            var content = await services.Get<IContentManager>();
            var recipes = await services.Get<IInstanceRecipes>();
            var instance = await instances.Create(new CreateInstanceRequest("Test", "1.21.4", LoaderType.Vanilla, null));
            foreach (var project in new[] { "vomHost", "bleibt", "eigenes" })
            {
                await File.WriteAllBytesAsync(Path.Combine(await content.Folder(instance.Id, ContentType.ResourcePack), project + ".zip"), [1, 2, 3]);
            }

            await content.Change(instance.Id, document =>
            {
                foreach (var project in new[] { "vomHost", "bleibt", "eigenes" })
                {
                    document.Resourcepacks.Add(new ContentEntry
                    {
                        File = project + ".zip", Name = project, Source = ContentSource.Modrinth, ProjectId = project, VersionId = "v1"
                    });
                }

                return Task.CompletedTask;
            });
            instance = await instances.Get(instance.Id);
            instance.ModLock = new ModLock { Level = ModLockLevel.Full };
            await instances.Save(instance);

            var recipe = new InstanceRecipe
            {
                Name = "Test", Minecraft = "1.21.4", Loader = "vanilla", ModLock = "pack",
                Content = [new RecipeContent("resourcepack", "modrinth", "bleibt", "v1")]
            };
            await recipes.Apply(instance.Id, recipe, ["resourcepack:vomHost", "resourcepack:bleibt"], new JobContext());

            var files = (await content.Sync(instance.Id)).Resourcepacks.Select(entry => entry.ProjectId).Order();
            Assert.Equal(["bleibt", "eigenes"], files);
            Assert.Equal(ModLockLevel.Pack, (await instances.Get(instance.Id)).ModLock.Level);
        }

        [Fact]
        public async Task RezeptSchluesselUndUngueltigeRezepte()
        {
            var recipes = await new TestServices().Get<IInstanceRecipes>();
            var recipe = new InstanceRecipe { Content = [new RecipeContent("mod", "modrinth", "abc", "v1"), new RecipeContent("shaderpack", "curseforge", "1", "2")] };
            Assert.Equal(["mod:abc", "shaderpack:1"], await recipes.ItemKeys(await recipes.Parse(await recipes.Serialize(recipe))));
            await Assert.ThrowsAsync<AxoException>(async () => await recipes.Parse("kein json"));
            await Assert.ThrowsAsync<AxoException>(async () => await recipes.ParseType("datapack"));
            await Assert.ThrowsAsync<AxoException>(async () => await recipes.RequireSource("https://boese.example"));
        }

        private async Task waitFor(Func<bool> condition)
        {
            for (var attempt = 0; attempt < 50 && !condition(); attempt++)
            {
                await Task.Delay(50);
            }
        }
    }
}
