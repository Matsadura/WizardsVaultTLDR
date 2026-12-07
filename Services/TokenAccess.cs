using System;
using System.Reflection;

namespace WizardsVaultGuide.Services {

    /// <summary>
    /// Where the module's API subtoken lives. Neither Gw2Sharp 1.7.4 nor Blish HUD exposes it publicly, so it is
    /// read through these non-public members. Kept free of Blish HUD types so tests can check the members still exist.
    /// </summary>
    public static class TokenAccess {

        public const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>Gw2Sharp's endpoint clients keep their connection in this (non-public) property.</summary>
        public const string ConnectionProperty = "Connection";

        /// <summary>Blish HUD's Gw2ApiManager keeps its ManagedConnection in this field.</summary>
        public const string ManagerConnectionField = "_connection";

        /// <summary>Finds the Connection property on a type or any of its base types.</summary>
        public static PropertyInfo FindConnectionProperty(Type type) {
            for (var t = type; t != null; t = t.BaseType) {
                var property = t.GetProperty(ConnectionProperty, Flags);
                if (property != null && typeof(Gw2Sharp.IConnection).IsAssignableFrom(property.PropertyType)) return property;
            }
            return null;
        }

        /// <summary>Reads the access token from a Gw2Sharp client (e.g. Gw2ApiClient.V2), or null.</summary>
        public static string FromClient(object client) =>
            client == null ? null : (FindConnectionProperty(client.GetType())?.GetValue(client) as Gw2Sharp.IConnection)?.AccessToken;

        /// <summary>Reads the access token from a Blish HUD Gw2ApiManager through its ManagedConnection, or null.</summary>
        public static string FromApiManager(object apiManager) {
            var managed = apiManager?.GetType().GetField(ManagerConnectionField, Flags)?.GetValue(apiManager);
            return managed == null ? null : (FindConnectionProperty(managed.GetType())?.GetValue(managed) as Gw2Sharp.IConnection)?.AccessToken;
        }
    }
}
