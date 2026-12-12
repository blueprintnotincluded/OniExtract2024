using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace OniExtract2024.Tests
{
    // Checks the Blueprints Expanded carrier table (OniExtract2024.Core BlueprintDataKeys) and
    // the threshold-unit table against the installed game's Assembly-CSharp.dll. Read as
    // metadata, never loaded: the net48 test host cannot load the game's types (see
    // docs/GAME_INTERNALS.md, "Probing the assembly"), and this needs no running game.
    //
    // Which building carries which key needs live prefabs, so that half is checked against an
    // export by tools/Test-Export.ps1 ("blueprint settings" spot checks).
    public class BlueprintDataKeysGameTests : IDisposable
    {
        private readonly PEReader pe;
        private readonly MetadataReader md;
        private readonly Dictionary<string, TypeDefinitionHandle> typesByName = new Dictionary<string, TypeDefinitionHandle>(StringComparer.Ordinal);

        public BlueprintDataKeysGameTests()
        {
            // The copy beside the test assembly (the reference is copied local); typeof() on a
            // game type would try to load it.
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assembly-CSharp.dll");
            pe = new PEReader(File.OpenRead(path));
            md = pe.GetMetadataReader();
            foreach (TypeDefinitionHandle h in md.TypeDefinitions)
                typesByName[ClrName(h)] = h;
        }

        public void Dispose() { pe.Dispose(); }

        // BlueprintDataKeyDetector resolves the table through typeof(Game).Assembly. It used
        // typeof(KMonoBehaviour) once, which is in Assembly-CSharp-firstpass, so every lookup
        // failed in game while the name checks below still passed.
        [Fact]
        public void TheDetectorsAnchorType_IsInAssemblyCSharp()
        {
            Assert.True(typesByName.ContainsKey("Game"));
            Assert.False(typesByName.ContainsKey("KMonoBehaviour"));
        }

        [Fact]
        public void EveryGameCarrierType_ExistsInTheGame()
        {
            var missing = BlueprintDataKeys.Carriers
                .Where(c => c.Kind != CarrierKind.ModComponentByName)
                .Select(c => c.TypeName)
                .Where(n => !typesByName.ContainsKey(n))
                .ToList();
            Assert.Empty(missing);
        }

        [Fact]
        public void EveryRuntimeAddedHost_AndItsFlag_ExistInTheGame()
        {
            foreach (var r in BlueprintDataKeys.RuntimeAdded)
            {
                Assert.True(typesByName.ContainsKey(r.HostTypeName), r.HostTypeName);
                Assert.True(typesByName.ContainsKey(r.AddedTypeName), r.AddedTypeName);
                if (r.RequiredHostBoolField != null)
                    Assert.Contains(r.RequiredHostBoolField, FieldNames(typesByName[r.HostTypeName]));
            }
        }

        // A class holding a FilteredStorage builds one, and FilteredStorage adds a TreeFilterable
        // to its root at spawn. Each such class must be a RuntimeAdded host, or be known not to
        // need one. A game update that adds a storage building fails here first.
        [Fact]
        public void EveryFilteredStorageHolder_IsARuntimeAddedHost()
        {
            var accounted = new HashSet<string>(BlueprintDataKeys.RuntimeAdded.Select(r => r.HostTypeName), StringComparer.Ordinal)
            {
                "FilteredStorage",
                // Its FilteredStorage lives on the state-machine instance, and its prefab has a
                // TreeFilterable already.
                "SpiceGrinder+StatesInstance",
                // Same for Storage Tile.
                "StorageTile+Instance",
                // Borrows the Refrigerator's (a property the Refrigerator sets); builds none.
                "FoodStorage",
                // A story-trait building, never in building.json.
                "LonelyMinionHouse+Instance",
            };
            var holders = TypesWithFieldOfType("FilteredStorage").Where(n => !accounted.Contains(n)).ToList();
            Assert.Empty(holders);
        }

        [Fact]
        public void EveryTurboModeImplementer_IsExported()
        {
            // BuildingSettingsBuilder.BuildTurboMode reads these two; another one gets the key
            // but no turboMode object.
            Assert.Equal(
                new[] { "AstronautTrainingCenter+Instance", "SpaceHeater" },
                Implementers("ITurboModeControl").OrderBy(n => n, StringComparer.Ordinal));
        }

        [Fact]
        public void EveryThresholdSwitch_HasAStoredUnit()
        {
            var unknown = Implementers("IThresholdSwitch")
                .Where(n => ThresholdSwitchUnits.StoredUnit(new[] { n }) == null)
                .ToList();
            Assert.Empty(unknown);
        }

        // ---- metadata helpers ----

        private string ClrName(TypeDefinitionHandle h)
        {
            TypeDefinition t = md.GetTypeDefinition(h);
            string name = md.GetString(t.Name);
            TypeDefinitionHandle outer = t.GetDeclaringType();
            if (!outer.IsNil) return ClrName(outer) + "+" + name;
            string ns = md.GetString(t.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        private IEnumerable<string> FieldNames(TypeDefinitionHandle h)
        {
            foreach (FieldDefinitionHandle f in md.GetTypeDefinition(h).GetFields())
                yield return md.GetString(md.GetFieldDefinition(f).Name);
        }

        // Types that declare the interface themselves (not those inheriting it).
        private IEnumerable<string> Implementers(string interfaceName)
        {
            foreach (var pair in typesByName)
            {
                TypeDefinition t = md.GetTypeDefinition(pair.Value);
                foreach (InterfaceImplementationHandle ih in t.GetInterfaceImplementations())
                {
                    EntityHandle iface = md.GetInterfaceImplementation(ih).Interface;
                    if (TypeNameOf(iface) == interfaceName) { yield return pair.Key; break; }
                }
            }
        }

        private IEnumerable<string> TypesWithFieldOfType(string typeName)
        {
            var provider = new NameProvider(this);
            foreach (var pair in typesByName)
            {
                foreach (FieldDefinitionHandle fh in md.GetTypeDefinition(pair.Value).GetFields())
                {
                    string fieldType = md.GetFieldDefinition(fh).DecodeSignature(provider, null);
                    if (fieldType == typeName) { yield return pair.Key; break; }
                }
            }
        }

        private string TypeNameOf(EntityHandle h)
        {
            switch (h.Kind)
            {
                case HandleKind.TypeDefinition:
                    return ClrName((TypeDefinitionHandle)h);
                case HandleKind.TypeReference:
                {
                    TypeReference r = md.GetTypeReference((TypeReferenceHandle)h);
                    string ns = md.GetString(r.Namespace);
                    string name = md.GetString(r.Name);
                    return ns.Length == 0 ? name : ns + "." + name;
                }
                default:
                    return null;
            }
        }

        // Decodes a field signature to a plain type name; anything but a named type is "".
        private sealed class NameProvider : ISignatureTypeProvider<string, object>
        {
            private readonly BlueprintDataKeysGameTests owner;
            public NameProvider(BlueprintDataKeysGameTests owner) { this.owner = owner; }
            public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte kind) => owner.ClrName(h);
            public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte kind) => owner.TypeNameOf(h);
            public string GetPrimitiveType(PrimitiveTypeCode c) => "";
            public string GetSZArrayType(string e) => "";
            public string GetArrayType(string e, ArrayShape s) => "";
            public string GetByReferenceType(string e) => "";
            public string GetPointerType(string e) => "";
            public string GetGenericInstantiation(string g, ImmutableArray<string> a) => "";
            public string GetGenericTypeParameter(object c, int i) => "";
            public string GetGenericMethodParameter(object c, int i) => "";
            public string GetFunctionPointerType(MethodSignature<string> s) => "";
            public string GetModifiedType(string m, string u, bool req) => u;
            public string GetPinnedType(string e) => "";
            public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte kind) => "";
        }
    }
}
