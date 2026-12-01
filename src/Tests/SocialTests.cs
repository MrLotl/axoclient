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
        private ServiceNotification notification(int id, bool read = false) => new(id.ToString(), "capeReview", [], id, read);

        [Fact]
        public async Task BenachrichtigungenWerdenUeberNeustartsHinwegNurEinmalVerarbeitet()
        {
            var services = new TestServices();
            var manager = services.Get<INotificationManager>();
            await manager.Load();

            // Umstieg: beim ersten Mal zählt nur Ungelesenes
            var first = manager.TakeUnprocessed("anna", [notification(5, read: true), notification(7)]);
            Assert.Equal(["7"], first.Select(item => item.Id));
            // Danach alles Neue, das älteste zuerst
            var second = manager.TakeUnprocessed("anna", [notification(9), notification(8, read: true), notification(7)]);
            Assert.Equal(["8", "9"], second.Select(item => item.Id));
            // Ein anderes Konto hat seinen eigenen Stand
            Assert.Single(manager.TakeUnprocessed("ben", [notification(3)]));

            await waitFor(() => File.Exists(services.Paths.NotificationsJson));
            await Task.Delay(200);
            var restarted = new TestServices(services.Paths.Root).Get<INotificationManager>();
            await restarted.Load();
            Assert.Empty(restarted.TakeUnprocessed("anna", [notification(9), notification(8)]));
        }

        [Fact]
        public async Task LokaleEintraegeUeberlebenDenNeustart()
        {
            var services = new TestServices();
            var manager = services.Get<INotificationManager>();
            await manager.Load();
            manager.Add("modUpdates", new TextRef("notifications.modUpdates", ("count", 2)), new() { ["instanceId"] = "abc" }, "modUpdates:abc");
            manager.Add("chatMessage", new TextRef("notifications.chatMessage"), new() { ["chat"] = "x" }, "chat:x");
            await waitFor(() => File.Exists(services.Paths.NotificationsJson) && File.ReadAllText(services.Paths.NotificationsJson).Contains("chat:x"));

            var restarted = new TestServices(services.Paths.Root).Get<INotificationManager>();
            await restarted.Load();
            Assert.Equal(2, restarted.All.Count);
            restarted.RemoveByPrefix("chat:");
            Assert.Single(restarted.All);
            // Die Zuordnung zur Instanz muss auch nach dem Laden noch als Text ankommen
            restarted.RemoveForInstance("abc");
            Assert.Empty(restarted.All);
        }

        [Fact]
        public void WeltInfosZaehlenNurVomErwartetenGastgeber()
        {
            var channel = new TestServices().Create<LiveChannel>();
            var host = new string('a', 32);
            var message = JsonSerializer.Serialize(new { type = "world", uuid = host, info = new { minecraft = "1.21" } });
            Assert.NotNull(channel.worldOf(message, "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
            Assert.Null(channel.worldOf(message, new string('b', 32)));
            Assert.Null(channel.worldOf("{\"type\":\"emote\",\"uuid\":\"" + host + "\"}", host));
        }

        [Fact]
        public async Task RezeptEntferntNurWasDieVorigeFassungMitgebrachtHat()
        {
            var services = new TestServices();
            var instances = services.Get<IInstanceManager>();
            var content = services.Get<IContentManager>();
            var recipes = services.Get<IInstanceRecipes>();
            var instance = await instances.Create(new CreateInstanceRequest("Test", "1.21.4", LoaderType.Vanilla, null));
            foreach (var project in new[] { "vomHost", "bleibt", "eigenes" })
            {
                await File.WriteAllBytesAsync(Path.Combine(content.Folder(instance.Id, ContentType.ResourcePack), project + ".zip"), [1, 2, 3]);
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
        public void RezeptSchluesselUndUngueltigeRezepte()
        {
            var recipes = new TestServices().Get<IInstanceRecipes>();
            var recipe = new InstanceRecipe { Content = [new RecipeContent("mod", "modrinth", "abc", "v1"), new RecipeContent("shaderpack", "curseforge", "1", "2")] };
            Assert.Equal(["mod:abc", "shaderpack:1"], recipes.ItemKeys(recipes.Parse(recipes.Serialize(recipe))));
            Assert.Throws<AxoException>(() => recipes.Parse("kein json"));
            Assert.Throws<AxoException>(() => recipes.ParseType("datapack"));
            Assert.Throws<AxoException>(() => recipes.RequireSource("https://boese.example"));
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
