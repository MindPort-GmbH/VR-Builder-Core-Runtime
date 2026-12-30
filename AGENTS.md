# MindPort Process Engine

This package owns the process model, lifecycle, runtime services, storage and serialization in the `VRBuilder.Core` assembly. Keep editor authoring in VR Builder Core. Preserve platform and editor compilation guards.

- Use `LifeCycle`, the entity owners and `ProcessRunner` for execution. Keep activation, abort and fast-forward deterministic. Persist scene references by stable GUID.
- Treat public interfaces, nested entity data, type keys, parameter names and legacy JSON type resolution as compatibility contracts. Preserve mechanics, layout and per-user file boundaries when changing persistence.
- Before adding a behavior, condition or parameter, inspect an existing entity of the same kind and the registry and converters under `Source/Serialization/Pef/`. Preserve the registered tag convention for the owner. Cover key resolution, construction and save/load round trips. For a rename, account for existing V5 files and legacy JSON independently.
- Check the package manifest and `Source/VRBuilder.Core.asmdef` for supported dependencies and compile gates. Run the relevant lifecycle or serialization suites from `co.mindport.vrbuilder.tests`, including legacy import when affected. Report unavailable sibling tests and platform checks.


## Behaviors and Conditions in the V5 Format
See [Process files](README.md#process-files) and [Type keys](README.md#type-keys). Inspect the converters under `Source/Serialization/Pef/` for supported parameter types.

Rules for agents:
- Every concrete behavior or condition carries `[ProcessTypeKey("[Tag]Area.Name")]` on the entity class (not on `EntityData`). A save that holds a type without a usable key is refused, and the error names every such type.
- Open generics carry one attribute per closed type, each with `closedType` (for example `typeof(SetValueBehavior<float>)`). A non-generic type carries exactly one key.
- Key form: `[Tag]Segment.Segment...`. Tag starts with an ASCII letter, then letters or digits. Segments start with a letter and may contain letters, digits and `_`. `[VRB]` is VR Builder's tag. Use your own tag and never derive it from an assembly or namespace.
- A key is frozen. Renaming the C# class, its namespace or its `EntityData` changes no file. Changing a key changes saved files: the format has no alias, so old files load as placeholders.
- Parameters are public `[DataMember]` properties with a setter (or public fields) of `EntityData` or of nested value classes. A property without a setter saves but cannot load: the entity becomes a placeholder. The exception is an `EntityReference<T>` member, which is updated in place. The default parameter name is the C# member name. Only a `[ProcessParameter]` name is checked (it must be PascalCase, or the save is refused). A C# member name is not checked, but it should be PascalCase (spec 11.3). Two members with one parameter name refuse the save. Use `[ProcessParameter("Name")]` to freeze a name. When a member is renamed without it, the old value stays in the file as an unknown key, written back unread, and the member loads its default.
- `Name`, `Metadata`, `IsCompleted`, `IsOptionalChapter`, `[IgnoreDataMember]`, `[Obsolete]`, static members and entity lists are never parameters.
- Use only the value types the format supports. A `Nullable<T>` holding a value, custom structs, `Quaternion`, `Vector2Int`/`Vector3Int`, and dictionaries with non-string keys are refused on save. Null is omitted. Structs are refused because the object converter takes only classes and interfaces. Colors, animation curves and resource assets are lossy.
- A value whose declared type is abstract or an interface, or whose runtime type differs from its declared type, needs a type key on its runtime class. A concrete value class with the declared type needs no key.
- Entity constructors: keep a public parameterless constructor marked `[JsonConstructor, Preserve]`, as the built-ins do. Reading creates entities through it.
- Legacy V4 JSON stores full C# type names, so a class rename also affects JSON loading. Such a file becomes a placeholder unless exactly one installed type has the full name.
- Keyed types are found by reflection over the loaded assemblies. The default registry is built once per session and is tolerant: a type with a key problem is left out, and saving an instance of it is refused.

Checklist for a new behavior or condition:
1. Entity class with `[DataContract(IsReference = true)]` (every built-in entity has it, and V4 JSON relies on it; the V5 format itself reads only `[DataMember]`), `EntityData` nested with `[DataContract(IsReference = true)]` recommended, and a parameterless constructor marked `[JsonConstructor, Preserve]`.
2. Exactly one `[ProcessTypeKey]` per concrete type (or one per closed type of an open generic), with the owning package’s tag (reserve `VRB` for VR Builder).
3. Parameters: `[DataMember]`, PascalCase names, supported value types only, `[ProcessParameter]` for any renamed member.
4. Lifecycle: behaviors override `GetActivatingProcess`, `GetActiveProcess` and `GetDeactivatingProcess`; conditions override `GetActiveProcess`. No bypass of `LifeCycle`.
5. Editor integration as needed: a `MenuItem<IBehavior>` or `MenuItem<ICondition>` subclass with a public parameterless constructor (the allowed-items settings create it), and an optional `[DefaultProcessDrawer]` (IMGUI) and `[DefaultProcessElementDrawer]` (UI Toolkit) drawer.
6. Tests: the key resolves through `ProcessTypeRegistry`, and a process that holds the entity round-trips through the serializer.
