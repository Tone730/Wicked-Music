using System;
using System.Linq;
using System.Xml.Linq;
using Vesper;

namespace WickedMusic.PodcastTests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("RSS metadata, enclosure, duration and artwork", TestRssFeed);
            Run("Atom enclosure and media thumbnail", TestAtomFeed);
            Run("Reject non-HTTP audio enclosures", TestUnsafeEnclosure);
            Run("Cap parsed feed at 500 episodes", TestEpisodeLimit);
            Run("Reject unsupported feed roots", TestUnsupportedRoot);
            Run("Fallback to feed host when title is absent", TestTitleFallback);
            Run("Import only HTTP OPML feeds and deduplicate", TestOpmlImport);
            Run("Reject DTD and external entity OPML", TestOpmlDtdRejection);
            Run("Import nested OPML folders", TestNestedOpmlImport);
            Run("Bound oversized OPML imports", TestOpmlImportLimits);
            Run("Bound OPML outline scanning", TestOpmlOutlineLimit);
            Run("Reject oversized OPML documents", TestOpmlDocumentSizeLimit);
            Run("Export OPML safely and round-trip subscriptions", TestOpmlExportRoundTrip);
            Run("Provider registry accepts and normalizes trusted providers", TestProviderRegistration);
            Run("Provider registry rejects invalid provider metadata", TestProviderValidation);
            Run("Provider registry snapshots are isolated", TestProviderSnapshot);
            Run("Provider metadata is read once and remains stable", TestProviderMetadataStability);
            Run("Provider adapter delegates search and cancellation", TestProviderSearchDelegation);
            Run("Provider registry enforces a bounded provider count", TestProviderCapacity);
            Run("Provider registry supports concurrent registration", TestProviderConcurrency);

            Console.WriteLine();
            Console.WriteLine("Podcast parser tests: {0} passed, {1} failed.", _passed, _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine("FAIL " + name + ": " + ex.Message);
            }
        }

        private static void TestRssFeed()
        {
            var doc = XDocument.Parse(
                "<rss version='2.0' xmlns:itunes='http://www.itunes.com/dtds/podcast-1.0.dtd'>" +
                "<channel><title>Bench Radio</title><description><![CDATA[<p>Fresh <b>episodes</b></p>]]></description>" +
                "<itunes:image href='https://cdn.example/show.jpg'/>" +
                "<item><title>Episode One</title><description>Test episode</description>" +
                "<enclosure url='https://cdn.example/one.mp3' length='12345' type='audio/mpeg'/>" +
                "<itunes:duration>00:12:34</itunes:duration></item></channel></rss>");

            var result = PodcastFeedService.ParseFeed(doc, "https://feeds.example/show.xml");
            Assert(result.Title == "Bench Radio", "RSS title was not parsed.");
            Assert(result.Episodes.Count == 1, "RSS episode count was incorrect.");
            Assert(result.Episodes[0].AudioUrl == "https://cdn.example/one.mp3", "RSS enclosure was not parsed.");
            Assert(result.Episodes[0].DurationSeconds == 754, "RSS duration was not parsed.");
            Assert(result.Episodes[0].FileSizeBytes == 12345, "RSS enclosure length was not parsed.");
            Assert(result.Episodes[0].ArtworkUrl == "https://cdn.example/show.jpg", "Show artwork fallback failed.");
            Assert(result.Description.Contains("Fresh episodes"), "RSS description cleanup failed.");
        }

        private static void TestAtomFeed()
        {
            var doc = XDocument.Parse(
                "<feed xmlns='http://www.w3.org/2005/Atom' xmlns:media='http://search.yahoo.com/mrss/'>" +
                "<title>Atom Cast</title><subtitle>Atom description</subtitle>" +
                "<entry><id>episode-1</id><title>Atom Episode</title>" +
                "<link rel='enclosure' type='audio/mpeg' href='https://cdn.example/atom.mp3'/>" +
                "<media:thumbnail url='https://cdn.example/atom.jpg'/></entry></feed>");

            var result = PodcastFeedService.ParseFeed(doc, "https://feeds.example/atom.xml");
            Assert(result.Title == "Atom Cast", "Atom title was not parsed.");
            Assert(result.Episodes.Count == 1, "Atom episode was not parsed.");
            Assert(result.Episodes[0].AudioUrl == "https://cdn.example/atom.mp3", "Atom enclosure was not parsed.");
            Assert(result.Episodes[0].ArtworkUrl == "https://cdn.example/atom.jpg", "Atom episode artwork was not parsed.");
        }

        private static void TestUnsafeEnclosure()
        {
            var doc = XDocument.Parse(
                "<rss><channel><title>Unsafe Test</title><item><title>Bad</title>" +
                "<enclosure url='file:///C:/secret.mp3' type='audio/mpeg'/></item></channel></rss>");
            var result = PodcastFeedService.ParseFeed(doc, "https://feeds.example/unsafe.xml");
            Assert(result.Episodes.Count == 0, "A non-HTTP enclosure was accepted.");
        }

        private static void TestEpisodeLimit()
        {
            var channel = new XElement("channel", new XElement("title", "Large Feed"));
            for (int i = 0; i < 503; i++)
            {
                channel.Add(new XElement("item",
                    new XElement("title", "Episode " + i),
                    new XElement("enclosure", new XAttribute("url", "https://cdn.example/" + i + ".mp3"))));
            }

            var result = PodcastFeedService.ParseFeed(new XDocument(new XElement("rss", channel)),
                "https://feeds.example/large.xml");
            Assert(result.Episodes.Count == 500, "Feed episode limit was not enforced.");
        }

        private static void TestUnsupportedRoot()
        {
            bool threw = false;
            try
            {
                PodcastFeedService.ParseFeed(XDocument.Parse("<html><body>Not a feed</body></html>"),
                    "https://feeds.example/not-a-feed.xml");
            }
            catch (System.IO.InvalidDataException) { threw = true; }
            Assert(threw, "Unsupported feed root did not throw InvalidDataException.");
        }

        private static void TestTitleFallback()
        {
            var doc = XDocument.Parse("<rss><channel><item><title>Episode</title>" +
                "<enclosure url='https://cdn.example/a.mp3'/></item></channel></rss>");
            var result = PodcastFeedService.ParseFeed(doc, "https://feeds.example/path/feed.xml");
            Assert(result.Title == "feeds.example", "Feed host fallback was not applied.");
        }


        private static void TestOpmlImport()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                System.IO.File.WriteAllText(path,
                    "<opml version='2.0'><body>" +
                    "<outline text='Good' xmlUrl='https://feeds.example/good.xml'/>" +
                    "<outline title='Duplicate' xmlUrl='https://feeds.example/good.xml'/>" +
                    "<outline text='Unsafe' xmlUrl='file:///C:/secret.xml'/>" +
                    "<outline text='Missing' xmlUrl='javascript:alert(1)'/>" +
                    "</body></opml>");
                var feeds = PodcastFeedService.ImportOpml(path);
                Assert(feeds.Count == 1, "OPML did not filter unsafe or duplicate feeds.");
                Assert(feeds[0].FeedUrl == "https://feeds.example/good.xml", "OPML imported the wrong feed.");
            }
            finally { try { System.IO.File.Delete(path); } catch { } }
        }

        private static void TestNestedOpmlImport()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                System.IO.File.WriteAllText(path,
                    "<opml version='2.0'><body><outline text='Network Shows'>" +
                    "<outline text='Nested Show' xmlUrl='https://feeds.example/nested.xml'/>" +
                    "</outline></body></opml>");
                var feeds = PodcastFeedService.ImportOpml(path);
                Assert(feeds.Count == 1, "A feed nested inside an OPML folder was not imported.");
                Assert(feeds[0].Title == "Nested Show", "The nested feed title was not retained.");
                Assert(feeds[0].FeedUrl == "https://feeds.example/nested.xml", "The nested feed URL was not retained.");
            }
            finally { try { System.IO.File.Delete(path); } catch { } }
        }

        private static void TestOpmlImportLimits()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                var xml = new System.Text.StringBuilder();
                xml.Append("<opml version='2.0'><body>");
                for (int i = 0; i < 5100; i++)
                {
                    xml.Append("<outline text='Show ").Append(i)
                        .Append("' xmlUrl='https://feeds.example/").Append(i).Append(".xml'/>");
                }
                xml.Append("</body></opml>");
                System.IO.File.WriteAllText(path, xml.ToString());
                var feeds = PodcastFeedService.ImportOpml(path);
                Assert(feeds.Count == 5000, "OPML import did not enforce its 5,000-subscription limit.");
                Assert(feeds[0].FeedUrl == "https://feeds.example/0.xml", "OPML import changed the first subscription.");
                Assert(feeds[4999].FeedUrl == "https://feeds.example/4999.xml", "OPML import did not preserve the capped final subscription.");
            }
            finally { try { System.IO.File.Delete(path); } catch { } }
        }

        private static void TestOpmlOutlineLimit()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                var xml = new System.Text.StringBuilder();
                xml.Append("<opml version='2.0'><body>");
                for (int i = 0; i < 10000; i++)
                    xml.Append("<outline text='Folder ").Append(i).Append("'/>");
                xml.Append("<outline text='Beyond limit' xmlUrl='https://feeds.example/beyond-limit.xml'/>");
                xml.Append("</body></opml>");
                System.IO.File.WriteAllText(path, xml.ToString());
                var feeds = PodcastFeedService.ImportOpml(path);
                Assert(feeds.Count == 0, "OPML import scanned beyond its 10,000-outline limit.");
            }
            finally { try { System.IO.File.Delete(path); } catch { } }
        }


        private static void TestOpmlDocumentSizeLimit()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                // ImportOpml caps XML characters before materializing the document.
                string oversized = "<opml version='2.0'><body><outline text='" +
                    new string('x', 5 * 1024 * 1024) +
                    "' xmlUrl='https://feeds.example/oversized.xml'/></body></opml>";
                System.IO.File.WriteAllText(path, oversized);
                bool rejected = false;
                try { PodcastFeedService.ImportOpml(path); }
                catch (System.Xml.XmlException) { rejected = true; }
                Assert(rejected, "OPML import accepted a document beyond its XML character limit.");
            }
            finally { try { System.IO.File.Delete(path); } catch { } }
        }

        private static void TestOpmlExportRoundTrip()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                PodcastFeedService.ExportOpml(path, new[]
                {
                    new PodcastSubscription { Title = "News & Notes", FeedUrl = "https://feeds.example/news.xml" },
                    new PodcastSubscription { Title = "Unsafe", FeedUrl = "file:///C:/secret.xml" }
                });
                var feeds = PodcastFeedService.ImportOpml(path);
                Assert(feeds.Count == 1, "OPML export included an unsafe feed or lost the valid feed.");
                Assert(feeds[0].Title == "News & Notes", "OPML export did not preserve XML-escaped title text.");
                Assert(feeds[0].FeedUrl == "https://feeds.example/news.xml", "OPML export changed the feed URL.");
            }
            finally { try { System.IO.File.Delete(path); } catch { } }
        }

        private static void TestOpmlDtdRejection()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                System.IO.File.WriteAllText(path,
                    "<!DOCTYPE opml [<!ENTITY x SYSTEM 'file:///C:/Windows/win.ini'>]>" +
                    "<opml version='2.0'><body><outline text='&x;' xmlUrl='https://feeds.example/a.xml'/>" +
                    "</body></opml>");
                bool rejected = false;
                try { PodcastFeedService.ImportOpml(path); }
                catch (System.Xml.XmlException) { rejected = true; }
                Assert(rejected, "OPML DTD/entity declaration was not rejected.");
            }
            finally { try { System.IO.File.Delete(path); } catch { } }
        }


        private static void TestProviderRegistration()
        {
            var provider = new TestSearchProvider("  test.registry  ", " Test Provider ");
            Assert(WickedMusicProviderRegistry.Register(provider), "Valid provider was not registered.");
            Assert(!WickedMusicProviderRegistry.Register(new TestSearchProvider("TEST.REGISTRY", "Duplicate")),
                "Provider IDs were not treated as case-insensitive.");
            var registered = WickedMusicProviderRegistry.GetSearchProviders()
                .SingleOrDefault(p => p.Id == "test.registry");
            Assert(registered != null, "Registered provider ID was not normalized.");
            Assert(registered.DisplayName == "Test Provider", "Registered provider display name was not normalized.");
            Assert(WickedMusicProviderRegistry.Unregister(" TEST.REGISTRY "), "Provider could not be unregistered.");
            Assert(!WickedMusicProviderRegistry.Unregister("test.registry"), "Unregister succeeded twice.");
        }

        private static void TestProviderValidation()
        {
            Assert(!WickedMusicProviderRegistry.Register(null), "Null provider was accepted.");
            Assert(!WickedMusicProviderRegistry.Register(new TestSearchProvider(" ", "Name")),
                "Blank provider ID was accepted.");
            Assert(!WickedMusicProviderRegistry.Register(new TestSearchProvider("id", " ")),
                "Blank display name was accepted.");
            Assert(!WickedMusicProviderRegistry.Register(new TestSearchProvider(new string('x', 129), "Name")),
                "Overlong provider ID was accepted.");
            Assert(!WickedMusicProviderRegistry.Register(new ThrowingSearchProvider()),
                "Provider with throwing metadata getters was accepted.");
        }

        private static void TestProviderSnapshot()
        {
            var provider = new TestSearchProvider("snapshot.test", "Snapshot");
            Assert(WickedMusicProviderRegistry.Register(provider), "Snapshot provider registration failed.");
            var snapshot = WickedMusicProviderRegistry.GetSearchProviders();
            snapshot.Clear();
            Assert(WickedMusicProviderRegistry.GetSearchProviders().Any(p => p.Id == "snapshot.test"),
                "Mutating a provider snapshot changed the registry.");
            WickedMusicProviderRegistry.Unregister("snapshot.test");
        }

        private static void TestProviderMetadataStability()
        {
            var provider = new ChangingMetadataSearchProvider();
            Assert(WickedMusicProviderRegistry.Register(provider), "Provider with valid initial metadata was rejected.");
            var registered = WickedMusicProviderRegistry.GetSearchProviders()
                .SingleOrDefault(p => p.Id == "stable.metadata");
            Assert(registered != null, "Provider was not registered with its initial ID.");
            Assert(registered.DisplayName == "Stable Name", "Provider display name was not captured at registration.");
            Assert(provider.IdReads == 1, "Provider ID getter was read more than once.");
            Assert(provider.NameReads == 1, "Provider display-name getter was read more than once.");
            Assert(WickedMusicProviderRegistry.Unregister("stable.metadata"), "Stable provider could not be removed.");
        }

        private static void TestProviderSearchDelegation()
        {
            var provider = new RecordingSearchProvider();
            Assert(WickedMusicProviderRegistry.Register(provider), "Recording provider registration failed.");
            var registered = WickedMusicProviderRegistry.GetSearchProviders()
                .SingleOrDefault(p => p.Id == "recording.search");
            Assert(registered != null, "Recording provider was missing from the registry.");
            var cancellation = new System.Threading.CancellationTokenSource();
            cancellation.Cancel();
            var results = registered.Search("  test query  ", cancellation.Token);
            Assert(provider.LastQuery == "  test query  ", "Provider adapter changed the search query.");
            Assert(provider.LastToken == cancellation.Token, "Provider adapter did not forward cancellation.");
            Assert(results != null && results.Count == 1, "Provider adapter did not return provider results.");
            WickedMusicProviderRegistry.Unregister("recording.search");
        }

        private sealed class ChangingMetadataSearchProvider : IWickedMusicSearchProvider
        {
            public int IdReads { get; private set; }
            public int NameReads { get; private set; }
            public string Id { get { IdReads++; return IdReads == 1 ? " stable.metadata " : "changed.metadata"; } }
            public string DisplayName { get { NameReads++; return NameReads == 1 ? " Stable Name " : "Changed Name"; } }
            public System.Collections.Generic.IList<Track> Search(string query, System.Threading.CancellationToken token)
            {
                return new System.Collections.Generic.List<Track>();
            }
        }

        private sealed class RecordingSearchProvider : IWickedMusicSearchProvider
        {
            public string Id { get { return "recording.search"; } }
            public string DisplayName { get { return "Recording Search"; } }
            public string LastQuery { get; private set; }
            public System.Threading.CancellationToken LastToken { get; private set; }
            public System.Collections.Generic.IList<Track> Search(string query, System.Threading.CancellationToken token)
            {
                LastQuery = query;
                LastToken = token;
                return new System.Collections.Generic.List<Track> { new Track() };
            }
        }

        private static void TestProviderCapacity()
        {
            for (int i = 0; i < 32; i++)
            {
                Assert(WickedMusicProviderRegistry.Register(
                    new TestSearchProvider("capacity." + i, "Capacity " + i)),
                    "Provider registration failed before the documented capacity.");
            }
            Assert(WickedMusicProviderRegistry.GetSearchProviders().Count == 32,
                "Registry did not retain all providers up to its capacity.");
            Assert(!WickedMusicProviderRegistry.Register(
                new TestSearchProvider("capacity.overflow", "Overflow")),
                "Registry accepted a provider beyond its capacity.");
            for (int i = 0; i < 32; i++) WickedMusicProviderRegistry.Unregister("capacity." + i);
            Assert(WickedMusicProviderRegistry.Register(
                new TestSearchProvider("capacity.recovered", "Recovered")),
                "Registry did not accept a provider after capacity was freed.");
            WickedMusicProviderRegistry.Unregister("capacity.recovered");
        }

        private static void TestProviderConcurrency()
        {
            var accepted = 0;
            System.Threading.Tasks.Parallel.For(0, 32, i =>
            {
                if (WickedMusicProviderRegistry.Register(
                    new TestSearchProvider("parallel." + i, "Parallel " + i)))
                    System.Threading.Interlocked.Increment(ref accepted);
            });
            Assert(accepted == 32, "Concurrent registrations were lost.");
            var snapshot = WickedMusicProviderRegistry.GetSearchProviders();
            Assert(snapshot.Count(p => p.Id.StartsWith("parallel.", StringComparison.Ordinal)) == 32,
                "Concurrent registry snapshot was incomplete.");
            for (int i = 0; i < 32; i++) WickedMusicProviderRegistry.Unregister("parallel." + i);
        }

        private sealed class TestSearchProvider : IWickedMusicSearchProvider
        {
            public TestSearchProvider(string id, string name) { Id = id; DisplayName = name; }
            public string Id { get; private set; }
            public string DisplayName { get; private set; }
            public System.Collections.Generic.IList<Track> Search(string query, System.Threading.CancellationToken token)
            {
                return new System.Collections.Generic.List<Track>();
            }
        }

        private sealed class ThrowingSearchProvider : IWickedMusicSearchProvider
        {
            public string Id { get { throw new InvalidOperationException("bad ID"); } }
            public string DisplayName { get { return "Throwing"; } }
            public System.Collections.Generic.IList<Track> Search(string query, System.Threading.CancellationToken token)
            {
                return new System.Collections.Generic.List<Track>();
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
