using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Vesper
{
    /// <summary>Stable extension contracts for future optional Wicked Music plugins.</summary>
    public interface IWickedMusicPlugin
    {
        string Id { get; }
        string Name { get; }
        string Version { get; }
        void Initialize(IWickedMusicPluginHost host);
        void Shutdown();
    }

    public interface IWickedMusicPluginHost
    {
        string DataDirectory { get; }
        void RegisterFeature(string id, string displayName, Action openAction);
    }

    /// <summary>
    /// Optional provider contract for trusted extensions. Search runs on a worker thread;
    /// implementations must honor cancellation and return only playable or clearly
    /// preview-limited Track records with accurate source and attribution metadata.
    /// </summary>
    public interface IWickedMusicSearchProvider
    {
        string Id { get; }
        string DisplayName { get; }
        IList<Track> Search(string query, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Optional host capability. Existing feature-only hosts remain source-compatible;
    /// a host implementing this interface can accept provider registrations.
    /// </summary>
    public interface IWickedMusicSearchProviderHost : IWickedMusicPluginHost
    {
        void RegisterSearchProvider(IWickedMusicSearchProvider provider);
        void UnregisterSearchProvider(string providerId);
    }

    /// <summary>
    /// Thread-safe in-process registry. Registration does not load assemblies or
    /// sandbox provider code; callers must only register extensions they trust.
    /// </summary>
    public static class WickedMusicProviderRegistry
    {
        private const int MaxSearchProviders = 32;
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, IWickedMusicSearchProvider> Providers =
            new Dictionary<string, IWickedMusicSearchProvider>(StringComparer.OrdinalIgnoreCase);

        public static bool Register(IWickedMusicSearchProvider provider)
        {
            if (provider == null) return false;
            string id;
            string displayName;
            try
            {
                // Read extension metadata once: getters may be stateful or expensive.
                string rawId = provider.Id;
                string rawDisplayName = provider.DisplayName;
                id = rawId == null ? string.Empty : rawId.Trim();
                displayName = rawDisplayName == null ? string.Empty : rawDisplayName.Trim();
            }
            catch { return false; }
            if (string.IsNullOrWhiteSpace(id) || id.Length > 128 ||
                string.IsNullOrWhiteSpace(displayName) || displayName.Length > 128) return false;
            lock (Gate)
            {
                if (Providers.ContainsKey(id) || Providers.Count >= MaxSearchProviders) return false;
                Providers.Add(id, new RegisteredSearchProvider(provider, id, displayName));
                return true;
            }
        }

        private sealed class RegisteredSearchProvider : IWickedMusicSearchProvider
        {
            private readonly IWickedMusicSearchProvider _inner;

            public RegisteredSearchProvider(IWickedMusicSearchProvider inner, string id, string displayName)
            {
                _inner = inner;
                Id = id;
                DisplayName = displayName;
            }

            public string Id { get; private set; }
            public string DisplayName { get; private set; }

            public IList<Track> Search(string query, CancellationToken cancellationToken)
            {
                return _inner.Search(query, cancellationToken);
            }
        }

        public static bool Unregister(string providerId)
        {
            if (string.IsNullOrWhiteSpace(providerId)) return false;
            lock (Gate) return Providers.Remove(providerId.Trim());
        }

        public static IList<IWickedMusicSearchProvider> GetSearchProviders()
        {
            lock (Gate) return Providers.Values.ToList();
        }
    }
}
