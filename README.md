# VR-Builder-Core-Runtime
Engine-agnostic core architecture for VR Builder.

## Entity cloning

Entities no longer clone themselves. Inject an `IEntityCloner` and replace calls such as `process.Clone()` with `entityCloner.Clone(process)`. Runtime code can use the cloner exposed by `BaseRuntimeConfiguration`; editor integrations should expose a cloner built from their configured `IProcessSerializer`.

Cross-entity references should use `EntityReference<TEntity>`. The cloner discovers and remaps these values automatically, mapping references inside the owned graph to their copies and leaving external references unchanged. `ITransitionData.TargetStep` and `GoToChapterBehavior.EntityData.ChapterGuid` are obsolete compatibility facades; they remain serialized so existing process data still populates the typed references.

## Process files

`ProcessSerializerV5` is the default serializer of `BaseRuntimeConfiguration` and `DefaultEditorConfiguration`. Processes are stored as YAML: `Name.mech.yaml`, plus the part files it lists. The runtime reads the root and its parts strictly, and it always tries the YAML root first. If the YAML process does not load, the reason is logged and the JSON process (formats 1 to 4, read by `NewtonsoftJsonProcessSerializerV4`) is loaded instead. The layout and user files are not read at runtime.

### Custom configurations

- Editor: a subclass of `DefaultEditorConfiguration` that does not override `Serializer` gets the YAML serializer. To keep the JSON serializer, override the property:

```csharp
using VRBuilder.Core.Editor.Configuration;
using VRBuilder.Core.Serialization;

public class JsonEditorConfiguration : DefaultEditorConfiguration
{
    public override IProcessSerializer Serializer => new NewtonsoftJsonProcessSerializerV4();
}
```

  With the JSON serializer the editor reads and writes only JSON and ignores YAML files. The packaged demos exist only as YAML, so they do not open. The editor cloner also uses JSON. JSON edits made this way are not seen at runtime while YAML files exist, because the runtime still loads the YAML root first.

- Runtime: the protected constructor `BaseRuntimeConfiguration(StepLockHandlingStrategy, IProcessSerializer)` accepts a serializer. Passing `NewtonsoftJsonProcessSerializerV4` changes only the `Serializer` property and the cloner. The runtime still tries the YAML root first, so JSON-only loading is only possible for processes that have no YAML files.
- With the YAML serializer, the editor saves one root and its part files. The `IProcessAssetStrategy` of the configuration and its manifest (for example split chapter files) are not used for YAML processes. The YAML files use the file format `yaml`.

### Type keys

Each behaviour, condition, operation, audio data class and lockable property type that a process stores needs a type key. A value whose declared type is an interface or abstract class, or whose runtime type differs from its declared type, needs one too. A save is refused if one is missing, and the exception lists every such type. Put the attribute above the class:

```csharp
using VRBuilder.Core.Serialization.Pef;

[ProcessTypeKey("[Acme]Behaviors.CheckSeam")]
```

- The key has the form `[Tag]Kind.Name`. The tag starts with a letter and contains only letters and digits. Each part after the tag starts with a letter and contains only letters, digits and underscores. Use your own tag, not `VRB`, which the built-in types use.
- A generic class needs one `[ProcessTypeKey]` per closed type, with the closed type as second argument, for example `[ProcessTypeKey("[Acme]Behaviors.ScaleFloat", typeof(MyScaleBehavior<float>))]` on `public class MyScaleBehavior<T>`.
- Malformed keys and duplicate keys are reported by name by `ProcessTypeRegistry`. The affected types are left out of the registry.
- Only public properties and fields marked with `[DataMember]` are stored as parameters, under their member name. `[ProcessParameter("Name")]` sets another name. A name given this way must start with a capital letter and contain only letters and digits. A save is refused for an invalid name or for two members with the same parameter name.
- A `[DataMember]` parameter must be writable when the process loads. A public read-only property or a `readonly` field is written on save, but the next load rejects any value the file holds for it, and the behaviour or condition becomes a placeholder. Editing the file does not fix this. Give the member a setter (a `private set` is enough) or remove `[DataMember]` from it. Without `[DataMember]` the member is not a parameter: a value the file holds for it is ignored on load and written back unchanged on save. The exception is an entity reference, which is updated in place.
- In a YAML file, a behaviour or condition of a type that is not installed loads as a placeholder (`FallbackBehavior` or `FallbackCondition`), and so does a behaviour or condition holding a value of such a type. A step holding a placeholder does not start. A placeholder also results when a stored value cannot be read into its installed type. JSON files read by `NewtonsoftJsonProcessSerializerV4` get no placeholders: they fail to load instead.
