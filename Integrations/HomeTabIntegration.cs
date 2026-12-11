using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using WizardsVaultTLDR.Models;
using WizardsVaultTLDR.Services;
using WizardsVaultTLDR.UI;

namespace WizardsVaultTLDR.Integrations {

    /// <summary>
    /// Optional Home Tab integration. The contract assembly is resolved at runtime, so this module
    /// loads normally when Home Tab is not installed, and the block appears when it becomes available.
    /// </summary>
    internal sealed class HomeTabIntegration : IDisposable {

        private const string ContractsAssembly   = "HomeTab.Contracts";
        private const string ProviderInterface   = "entrhopi.HomeTab.Contracts.IHomeTabBlockProvider";
        private const string BlockInterface      = "entrhopi.HomeTab.Contracts.IHomeTabBlock";
        private const string RegistryType        = "entrhopi.HomeTab.Contracts.HomeTabBlockRegistry";
        private const string ProviderId          = "Matsadura.WizardsVaultTLDR";
        private const string BlockId             = "matsadura.wizardsvaulttldr.daily";
        private const string BlockDisplayName    = "Wizard's Vault Daily";

        private const string ProviderIdField = "ProviderIdValue";
        private const string BlockIdField    = "BlockIdValue";
        private const string DisplayNameField = "DisplayNameValue";
        private const string BlocksField     = "BlocksValue";
        private const string CreateField     = "CreateContentValue";

        private static readonly object SyncRoot = new object();
        private static Type _proxyType;
        private static Type _providerInterface;
        private static Type _blockInterface;
        private static Type _registryType;

        private static readonly Logger Logger = Logger.GetLogger<HomeTabIntegration>();

        private readonly VaultApiService           _vault;
        private readonly SettingEntry<bool>        _hideClaimed;
        private readonly SettingEntry<bool>[]      _trackSettings;
        private readonly Func<VaultObjective,bool> _trackFilter;
        private readonly Action                    _openWindow;

        private object _provider;
        private bool   _disposed;

        public HomeTabIntegration(VaultApiService vault, SettingEntry<bool> hideClaimed,
                                  SettingEntry<bool>[] trackSettings, Func<VaultObjective,bool> trackFilter,
                                  Action openWindow) {
            _vault         = vault;
            _hideClaimed   = hideClaimed;
            _trackSettings = trackSettings ?? Array.Empty<SettingEntry<bool>>();
            _trackFilter   = trackFilter;
            _openWindow    = openWindow;

            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
            TryRegister();
        }

        private void OnAssemblyLoad(object sender, AssemblyLoadEventArgs e) {
            if (string.Equals(e.LoadedAssembly.GetName().Name, ContractsAssembly, StringComparison.OrdinalIgnoreCase)) {
                TryRegister();
            }
        }

        private void TryRegister() {
            if (_provider != null || _disposed) return;

            lock (SyncRoot) {
                if (_provider != null || _disposed) return;

                try {
                    if (!ResolveContract()) return;

                    object provider = Activator.CreateInstance(_proxyType);
                    SetField(provider, ProviderIdField, ProviderId);
                    SetField(provider, BlockIdField, BlockId);
                    SetField(provider, DisplayNameField, BlockDisplayName);
                    SetField(provider, CreateField,
                             new Func<Control>(() => new HomeTabDailyBlockControl(
                                 _vault, _hideClaimed, _trackSettings, _trackFilter, _openWindow)));

                    // The generated proxy implements both interfaces, so the block list contains itself.
                    Type listType = typeof(List<>).MakeGenericType(_blockInterface);
                    var blocks = (IList)Activator.CreateInstance(listType);
                    blocks.Add(provider);
                    SetField(provider, BlocksField, blocks);

                    _registryType.GetMethod("Register", BindingFlags.Public | BindingFlags.Static)
                                 .Invoke(null, new[] { provider });
                    _provider = provider;

                    Logger.Debug("Registered the Wizard's Vault daily block with Home Tab.");
                } catch (Exception ex) {
                    Logger.Debug(ex, "Home Tab is not available; the optional daily block was not registered.");
                }
            }
        }

        private static void SetField(object instance, string name, object value) {
            _proxyType.GetField(name, BindingFlags.Public | BindingFlags.Instance).SetValue(instance, value);
        }

        private static bool ResolveContract() {
            if (_proxyType != null) return true;

            try {
                var contracts = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => string.Equals(a.GetName().Name, ContractsAssembly, StringComparison.OrdinalIgnoreCase))
                    ?? Type.GetType($"{ProviderInterface}, {ContractsAssembly}", false)?.Assembly;

                if (contracts == null) return false;

                _providerInterface = contracts.GetType(ProviderInterface, false);
                _blockInterface    = contracts.GetType(BlockInterface, false);
                _registryType      = contracts.GetType(RegistryType, false);

                if (_providerInterface == null || _blockInterface == null || _registryType == null) return false;

                _proxyType = BuildProxyType(_providerInterface, _blockInterface);
                return _proxyType != null;
            } catch (Exception ex) {
                Logger.Debug(ex, "Could not resolve the Home Tab contract assembly.");
                return false;
            }
        }

        /// <summary>
        /// Emits a tiny implementation of both Home Tab interfaces. This keeps the module free of a
        /// compile-time reference to HomeTab.Contracts, so Home Tab can remain an optional module.
        /// </summary>
        private static Type BuildProxyType(Type providerInterface, Type blockInterface) {
            string assemblyName = "WizardsVaultTLDR.HomeTabProxy." + Guid.NewGuid().ToString("N");
            var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(
                new AssemblyName(assemblyName), AssemblyBuilderAccess.Run);
            var module = assembly.DefineDynamicModule(assemblyName);
            var type = module.DefineType($"{assemblyName}.Proxy",
                                         TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class);

            type.AddInterfaceImplementation(providerInterface);
            type.AddInterfaceImplementation(blockInterface);

            var providerIdField = type.DefineField(ProviderIdField, typeof(string), FieldAttributes.Public);
            var blockIdField    = type.DefineField(BlockIdField, typeof(string), FieldAttributes.Public);
            var displayNameField = type.DefineField(DisplayNameField, typeof(string), FieldAttributes.Public);
            var blocksField     = type.DefineField(BlocksField, typeof(object), FieldAttributes.Public);
            var createField     = type.DefineField(CreateField, typeof(Func<Control>), FieldAttributes.Public);

            type.DefineDefaultConstructor(MethodAttributes.Public);

            foreach (var interfaceType in new[] { providerInterface, blockInterface }) {
                foreach (var method in interfaceType.GetMethods()) {
                    DefineMethod(type, method, providerIdField, blockIdField, displayNameField, blocksField, createField);
                }
            }

            return type.CreateType();
        }

        private static void DefineMethod(TypeBuilder type, MethodInfo interfaceMethod,
                                         FieldInfo providerIdField, FieldInfo blockIdField, FieldInfo displayNameField,
                                         FieldInfo blocksField, FieldInfo createField) {
            var attributes = MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final
                           | MethodAttributes.HideBySig | MethodAttributes.NewSlot;
            if (interfaceMethod.IsSpecialName) attributes |= MethodAttributes.SpecialName;

            var builder = type.DefineMethod(
                interfaceMethod.Name, attributes, interfaceMethod.ReturnType,
                interfaceMethod.GetParameters().Select(p => p.ParameterType).ToArray());

            var il = builder.GetILGenerator();

            switch (interfaceMethod.Name) {
                case "get_ProviderId":
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldfld, providerIdField);
                    il.Emit(OpCodes.Ret);
                    break;
                case "get_Id":
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldfld, blockIdField);
                    il.Emit(OpCodes.Ret);
                    break;
                case "get_DisplayName":
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldfld, displayNameField);
                    il.Emit(OpCodes.Ret);
                    break;
                case "GetBlocks":
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldfld, blocksField);
                    il.Emit(OpCodes.Castclass, interfaceMethod.ReturnType);
                    il.Emit(OpCodes.Ret);
                    break;
                case "CreateContent":
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldfld, createField);
                    il.Emit(OpCodes.Callvirt, typeof(Func<Control>).GetMethod("Invoke"));
                    il.Emit(OpCodes.Ret);
                    break;
                default:
                    throw new NotSupportedException(
                        $"The Home Tab contract member '{interfaceMethod.Name}' is not supported by this module version.");
            }

            type.DefineMethodOverride(builder, interfaceMethod);
        }

        public void Dispose() {
            AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;

            lock (SyncRoot) {
                _disposed = true;
                if (_provider == null) return;

                try {
                    _registryType.GetMethod("Unregister", BindingFlags.Public | BindingFlags.Static)
                                 .Invoke(null, new[] { _provider });
                } catch (Exception ex) {
                    Logger.Debug(ex, "Could not unregister the Wizard's Vault daily block from Home Tab.");
                } finally {
                    _provider = null;
                }
            }
        }
    }
}
