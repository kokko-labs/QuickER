# Value objects and extension

*English | [日本語](code-generation-extending.ja.md)*

This page is part of [Using the generated code](code-generation.md) and covers the following sections.

- [Value objects (`GenerateValueObjects`)](#value-objects-generatevalueobjects)
- [partial extension points](#partial-extension-points)
- [Extending the generated base classes](#extending-the-generated-base-classes)

## Value objects (GenerateValueObjects)

This option generates columns as a per-column value-object type (`CustomerIdValue` / `NameValue`, and so on) instead of a raw type such as `int` or `string` (default OFF; CLI `--generate-value-objects` / `GenerateValueObjects` in quicker.json / the "Turn all columns into value objects" checkbox in the "Value Objects" row of the GUI).
It can be chosen regardless of the DB-access selection (None / QuickER Repository / EF Core Repository), and it combines with multi-target, in-memory, and remote.

When ON, the columns of every table are grouped globally by column name, and one value-object type is generated per column name.
A foreign-key column that shares a name with a primary key shares the same type, so mixing up IDs becomes a compile error.
Entity properties and repository key types also become value objects.

```csharp
// ICustomerRepository : IRepository<CustomerEntity, CustomerIdValue>
var customer = await customers.GetByIdAsync(CustomerIdValue.Create(1));

// orders.GetByIdAsync(customer.CustomerId) is a compile error because it is not an OrderIdValue
```

The types of same-named columns and foreign-key columns are decided as follows.

| Case | Result |
|---|---|
| Same-named columns disagree on length or precision | A Warning diagnostic, and the definitions are unified into a single type by preferring the primary key's definition, or the widest definition when there is no primary key |
| Same-named columns disagree on the underlying C# type itself (a `varbinary` column and a `varchar` column, for example) | A generation-time error |
| A foreign-key column's name differs from the referenced column's | It shares the referenced (principal) column's value-object type, so `orders.ship_customer_id` becomes `CustomerIdValue` rather than `ShipCustomerIdValue`; columns whose type was shared are listed in an Info diagnostic at generation time |
| A foreign key of a foreign key | It resolves to the type at the end of the reference chain |
| A column caught in a mutual-reference cycle | It keeps its own name-derived type |
| One column references multiple principals that resolve to different types | A generation-time error |
| A pair whose underlying C# types disagree | Not shared: the column keeps its name-derived type |

A difference in the underlying C# type is an error because different value types cannot fold into one value object.
Align the column types in the ER diagram or rename the columns so they stay apart.
A foreign-key column shares the referenced type because the rule expresses "the same identifier is the same value type" in the type system, and it also satisfies EF Core's requirement that a foreign key and the principal key have matching CLR types.
A differently named foreign key, inevitable in a self-referencing table's `parent_node_id → node_id`, would fail EF Core's model validation under per-column-name typing.
Columns whose type was shared are listed because their name-derived type name changes.

### Generated types and validation

Each value object is a `sealed partial class` whose constructor is private and which can only be created through a static factory.
Validation code is generated automatically from the column definition in the diagram: maximum length for strings, and precision and scale for `decimal`, where out-of-range values are rejected rather than rounded.

A column with a **negative scale** (`numeric(10,-2)` on PostgreSQL, `NUMBER(10,-2)` on Oracle) is the exception: it gets no digit validation.
Such a column is written to make the database round to hundreds, and rejecting the values it rounds would block that very use.
Generation lists these columns as a note (Info); `[SqlColumnType]` carries no Precision / Scale for them and the EF Core model no `HasPrecision`.
The database rounds the value (`numeric(10,-2)` stores 1234 as 1200).

```csharp
var name = NameValue.Create("Alice");   // A validation violation throws ValueObjectValidationException

if (NameValue.TryCreate(input, out var vo, out var errors))   // Validate without throwing
{
    entity.Name = vo!;
}

var errorList = new List<string>();
NameValue.Validate(input, errorList);      // Validate without creating the value object
```

`Validate` adds any violations to the collection you pass, so it suits collecting the errors of several values in one place.
It returns true when *that call* found no violation, which stays meaningful even when the collection already holds errors from earlier values.

The base class is chosen according to the value type.
In addition to value-based equality (`==` / `Equals`), numeric and date/time types get comparison operators (`<` / `>=`, and so on), and strings get `Contains` / `StartsWith` / `EndsWith`.

### Integration with each feature (transparent support)

Value objects can be handled transparently throughout the generated code.
You rarely need to unwrap them to the raw value by hand.

| Feature | Behavior |
|---|---|
| QuickER Repository | SQL parameters are automatically converted to the wrapped value before binding, and reads restore the value object via `Create`. |
| `Query()` (expression tree) | Value-object comparisons, string `Contains`, and so on are translated directly to SQL. |
| EF Core mode | The Fluent configuration automatically applies a value conversion (`HasConversion`) and a translation plugin (server-side translation of string methods and `.Value` references). |
| Named query | Method parameters stay the raw type. The generated condition expression is converted to value-object comparisons automatically (IN lifts the list). |
| EditModel | The committed-value property is a value object such as `NameValue?`. The screen-binding property `BindingXxx` (string) validates with `TryCreate` and surfaces errors through `INotifyDataErrorInfo`. |
| JSON (`ToJson` / `Clone` / remote transfer) | Serialized **as the wrapped value** (`{"customerId": 1}`. The value object's wrapper structure does not appear in the JSON). |

> **Note**: reads from the DB or from JSON are also validated through `Create`.
> If existing data holds a value that does not pass validation, a read from the DB throws `InvalidOperationException` naming the column (the `ValueObjectValidationException` is its inner exception) and a read from JSON throws `ValueObjectValidationException`, so keep the extra validation you add in `OnValidate` consistent with existing data.

### GUID keys for string primary keys (UseGuidKeyForStringPrimaryKey)

Turning on `UseGuidKeyForStringPrimaryKey` (CLI `--use-guid-key-for-string-primary-key` / the GUI's "Use GuidKey for string primary keys") together with `GenerateValueObjects` makes the value object of a string primary key derive from a GUID-generating base class (`ValueObjectGuidKeyBase`).
A parameterless `Create()` then mints a new key.

```csharp
// When document_id is a string primary key
var id = DocumentIdValue.Create();   // A new key wrapping Guid.NewGuid() as a string
```

This lets you satisfy the "primary keys are application-assigned" prerequisite of repository generation without writing any key-generation logic.

Length validation still applies, exactly as it does for any other string value object.
The value object carries the column's declared width, so `Create` and `TryCreate` reject a value longer than it.
The generator leaves `[MaxLength]` off the entity property precisely because the value object owns that check.

The parameterless `Create()` always mints 36 characters (`Guid.NewGuid().ToString()`).
The option applies to every string primary key in the diagram, so it also turns a deliberately short key into a GUID key, a five-character code column for instance.
Generation warns by name for any such column narrower than 36 characters and then continues.
Auto-numbering on that column always fails length validation at run time, while assigning a short key explicitly keeps working.

Keys compare ordinally, so the comparison is case-sensitive.
QuickER never generates a `DEFAULT` clause, but if you add `DEFAULT NEWID()` to the column outside QuickER, SQL Server stores uppercase GUIDs while the application mints lowercase ones.
Mixing the two breaks key matching.

### Hand-written value objects

The bodies of `Create` / `TryCreate` / `Validate` live once on `ValueObjectBaseCore<TSelf, TValue>`, because an inherited static method satisfies a `static abstract` interface member.
A value object with no diagram column behind it, such as a mail address, a period, or a unit, is therefore written with three members: a private constructor, `New`, and `ValidateCore`.

```csharp
public sealed class ContactMailValue
    : ValueObjectStringBase<ContactMailValue>,
        IValueObject<ContactMailValue, string>
{
    private ContactMailValue(string value) : base(value) { }

    static ContactMailValue IValueObject<ContactMailValue, string>.New(string value) => new(value);

    static void IValueObject<ContactMailValue, string>.ValidateCore(
        string value, ref List<string>? errors)
    {
        if (!value.Contains('@'))
        {
            (errors ??= new List<string>()).Add("Mail address must contain '@'.");
        }
    }
}
```

- The shape is exactly what the generator emits, so `ContactMailValue.Create(...)` / `TryCreate` / `Validate` work as usual, and JSON conversion, SQL parameter binding, and row materialization treat the type like any generated value object.
- A value object without rules can omit `ValidateCore` entirely and needs only two members (the interface's default implementation validates nothing).
- `ValidateCore` receives the error list by reference and unallocated.
  Allocate it only when adding the first violation (`(errors ??= new List<string>()).Add(...)`), so creating a valid value allocates nothing.
- For a reference-typed value (`string` / `byte[]`), reject `null` in `ValidateCore` when the input is not trusted.
  A value object never wraps null, since a nullable column keeps the property itself null, and the generated ones report a null input as a validation error.
  `ValueObjectRules.ValidateRequired(value, DisplayName, ref errors)`, the very call the generated ones make, does it for you and returns false when the rules that follow must be skipped.
- `New` and `ValidateCore` are explicit implementations, so they stay off the type's public surface.
  Calling `TVo.New` through a generic type parameter would skip validation, so never call `New` yourself: validation belongs to `Create` / `TryCreate`.
  `New` receives only values that have passed validation, and every creation path reaches it after the declared instances have been looked up.
  A direct call therefore skips that lookup too: for a type with `[DeclaredInstance]` fields it returns a new instance instead of the declared one, carrying only what `New` passes to the constructor, and it builds a value outside the declared set.
  So a hand-written `New` can be reached, and its comments should not say otherwise.
  `New` is hidden from IntelliSense when the runtime comes from the package (`[EditorBrowsable(EditorBrowsableState.Never)]`); with the inline runtime in the same project, it still shows.
- Pick the base by value type: `ValueObjectStringBase` (string), `ValueObjectOrderedBase<TSelf, TValue>` (numbers and date/time), `ValueObjectBooleanBase`, `ValueObjectBinaryBase`, `ValueObjectGuidKeyBase` (GUID-as-string keys), or `ValueObjectBase<TSelf, TValue>` directly for anything else.

### Creating from a raw value (CSV and spreadsheet imports)

`TryCreateFrom` and `CreateFrom` build a value object from a value that is not already the underlying type, such as a CSV field, a spreadsheet cell, or a form field.

```csharp
// Read the cell (a string, a double, a DateTime - whatever it holds) in a given culture
if (QuantityValue.TryCreateFrom(cell, culture, out var quantity, out var errors))
{
    entity.Quantity = quantity;      // a blank cell leaves quantity null, and that is not an error
}

var amount = AmountValue.CreateFrom(cell, culture);   // throwing version; a blank cell returns null
```

`IValueObject<TSelf>` does not name the underlying type, so import code needs no branch per value object.

```csharp
private static T? ReadCell<T>(IXLTableRow row, int column, IFormatProvider? culture, List<string> errors)
    where T : class, IValueObject<T>
{
    if (T.TryCreateFrom(row.Cell(column).Value, culture, out var value, out var messages))
    {
        return value;
    }

    errors.Add(BuildCellErrorMessage(row, column, messages));

    return null;
}
```

- **A blank cell is not a violation.**
  `null`, `DBNull`, and an empty string mean "not filled in": the call returns `true` with a null result and adds no errors, matching the rule that a nullable column keeps the property itself null.
  Whether the field is required is the edit model's required check to decide.
  A type can claim absent inputs as a value of its own through the `ConvertAbsentInput` hook described below, in which case the result is that instance instead of null.
  A whitespace-only string is not absent and goes through the ordinary conversion.
- **The culture is the caller's.**
  `null` means the invariant culture.
  To read a date a person wrote (`28/08/2026`), pass the culture it was written in.
- **Numeric text may carry group separators.**
  A spreadsheet hands back `1,234` for a column formatted that way, so numeric targets are parsed with an explicit `NumberStyles`.
  An integral target still rejects a decimal point, so `1,234.5` does not pass as an `int`.
  A number that is not text is held to the same rule: an integral target (an enum included) rejects a `double`, `float` or `decimal` with a fractional part instead of rounding it.
  A whole number such as `2.0`, the shape a spreadsheet's numeric cell arrives in, still passes.
- **A date and time without an offset takes the time zone of the PC running the code.**
  A `DateTimeOffset` value object gets that PC's offset both from text without an offset and from a spreadsheet's date cell (a `DateTime`).
  Only a `DateTime` of `DateTimeKind.Utc` gets offset 0.
  A `TimeSpan` value object cannot be created from a date cell.
- **Text that would be read as another value is refused.**
  Write a time of 24 hours or more with its days, as `1.06:10:00`, not as `30:10:00`.
  A PostgreSQL `cidr` value refuses `10.0.0.1/8`, which has a bit set outside the network, and a shortened address such as `1/32`.
  The edit models' input fields refuse the same forms.
- **Binary text is read as Base64**, the same notation the edit models' binding input accepts, so the screen and an import never disagree on the spelling.
  A `byte[]` value passes through as is.
- Past the conversion this is the ordinary `TryCreate`, so the type's own validation applies unchanged: maximum length, precision, and `OnValidate`.
- The message for a value that could not be converted is `ValueObjectValidationMessages.InputNotConvertible`.
- Overloads without the culture (`TryCreateFrom(raw, out var value, out var errors)` and `CreateFrom(raw)`) use the invariant culture, which is what machine-produced data wants, such as a serialized payload or a fixed export format.
  Text a person wrote or a spreadsheet formatted belongs to a culture, so pass one: `CreateFrom(raw, provider)` / `TryCreateFrom(raw, provider, ...)`.

### Accepting only declared instances (enumeration-like value objects)

A concept whose values are a closed set, such as a mode, a category, or a status, can be a value object that only ever hands back the instances it declares as `static readonly`.

#### Declaring instances with attributes

The declarative form is an attribute on the fields.

```csharp
// Extend the generated StatusValue (an int column) into an enumeration - no other code needed
public sealed partial class StatusValue
{
    [DeclaredInstance, Display(Name = "Preparing")]
    public static readonly StatusValue Preparing = new(1);

    [DeclaredInstance, Display(Name = "In progress")]
    public static readonly StatusValue InProgress = new(2);

    [DeclaredInstance, Display(Name = "Completed")]
    public static readonly StatusValue Completed = new(9);

    public override string DisplayValue => DeclaredDisplayName ?? base.DisplayValue;
}
```

The marked fields form the type's whole set of values.

- **Every creation path returns the declared instance itself**, whether through `Create` / `TryCreate`, a database read, or a JSON restore.
- **Any other value is rejected as a validation error.**
  The wording is replaceable through `ValueObjectValidationMessages.ValueNotDeclared`, where the display name and the rejected value arrive as arguments like every other message.
- `StatusValue.GetDeclaredInstances()` lists the instances in declaration order, a ready-made source for a selection list.
- A `[Display(Name = ...)]` on the field is available as the protected `DeclaredDisplayName`, which makes the `DisplayValue` override above a one-liner.
- A convenience constant the set should not contain is simply left unmarked.

The fields have to take a particular shape.
Each one must be `public static readonly` of the declaring type, and it must be initialized with the private constructor (`new(...)`, which the partial class can reach) rather than `Create`.
`Create` validates, and validation consults the declared set that is still being built at that point.
A field of any other shape, and a duplicate value, are reported on first use.

One shape cannot be detected, though.
**A field left without an initializer, and therefore permanently null, cannot be told apart from a field whose initialization is still running**, so the set silently stays inactive and every creation rescans.
The compiler flags such a field (CS8618 / CS0649); do not leave those warnings unresolved.

The attribute works on a hand-written value object the same way, and it is not supported on a binary (`byte[]`) value object.

A declared instance can also claim its input notation.
`InputText` reads that exact string input as the instance, and `ClaimsAbsent` claims the absent input (null, `DBNull`, an empty string).
A notation like "a mark or a blank cell" therefore closes in two declarations, reading (input) and display (`[Display]`) together.

```csharp
// A flag column written as "○" or a blank cell: ○ → Marked, blank → Unmarked, display via [Display]
public sealed partial class MarkValue
{
    [DeclaredInstance(InputText = "○"), Display(Name = "○")]
    public static readonly MarkValue Marked = new(true);

    [DeclaredInstance(ClaimsAbsent = true), Display(Name = "")]
    public static readonly MarkValue Unmarked = new(false);

    public override string DisplayValue => DeclaredDisplayName ?? base.DisplayValue;
}
```

- Matching is exact and ordinal (no trimming, no case folding, no culture) and applies to string inputs only, ahead of the ordinary conversion.
  A non-string input (`true`, `9`) and a convertible string (`"True"` / `"9"`) take the ordinary conversion and resolve to the same declared instance.
- The notations apply to `TryCreateFrom` / `CreateFrom` only; an edit model's blank input and a database NULL are unchanged.
- A `[Display]` name is display-only and is never read as input, since an accepted notation is declared explicitly with `InputText`.
- At most one field may declare `ClaimsAbsent`.
  A duplicate `InputText`, and an empty `InputText`, are reported on first use.
  An empty one can never match, because an empty input is absent first, and `ClaimsAbsent` is what was meant.
- The hooks below (`ConvertCustomInput` / `ConvertAbsentInput`) win over the declared notations.
  Normalization, aliases, and anything an exact match cannot express stay their territory.

#### Extending with hooks

The hooks in this section remain for the shapes the attribute cannot express, such as a lookup with logic of its own (normalization, aliases) or a per-type error wording, and they compose with it.
`GetDefinedInstance` is consulted ahead of the declared set, and an `OnValidate` runs in addition to the membership check.
A generated type's `New` cannot be replaced and its `TryGetDefined` is already emitted as a bridge, so the extension goes into the partial methods the bridges consult.
That keeps it self-contained in the user's partial, with no generator option involved.

```csharp
// Extend the generated ModeValue (an int column) into an enumeration through the hooks alone
// (the table, the lookup and the rejection are all yours)
public sealed partial class ModeValue
{
    public static readonly ModeValue List = new(1) { ModeName = "List" };
    public static readonly ModeValue Edit = new(2) { ModeName = "Edit" };

    // Built once: the hooks below run on every creation (per column per row when rows are read), so keep them allocation-free
    private static readonly Dictionary<int, ModeValue> Defined =
        new[] { List, Edit }.ToDictionary(x => x.Value);

    public string ModeName { get; private init; } = string.Empty;

    public static IEnumerable<ModeValue> GetList() => Defined.Values;

    static partial void GetDefinedInstance(int value, ref ModeValue? defined) =>
        defined = Defined.GetValueOrDefault(value);

    // GetDefinedInstance alone does not reject an undefined value - it only falls through to New. Write the pair
    static partial void OnValidate(int value, ref List<string>? errors)
    {
        if (!Defined.ContainsKey(value))
        {
            (errors ??= new List<string>()).Add($"Screen mode {value} is not defined.");
        }
    }
}
```

> **Note**: built from hooks, the rejection does not come for free.
> `GetDefinedInstance` only decides what to return for a value that already passed validation, so without the `OnValidate` above a value outside the set quietly falls through to `New` and "only declared instances" no longer holds.
> And never call `Create` / `TryCreate` / `TryCreateFrom` from inside a hook: every creation path runs through it, so the call recurses with no way to catch the resulting stack overflow.

Like the attribute, the hooks sit on the `Create` / `TryCreate` side.
A row read from the database and a value restored from JSON therefore return the declared instance too, and an instance missing its extra state (`ModeName` here) never gets into circulation.

A hand-written value object has no partial hooks; it implements the corresponding interface hooks directly.
`GetDefinedInstance` maps to `TryGetDefined`, `OnValidate` to `ValidateCore` (that one is the validation body itself), and, below, `ConvertCustomInput` to `TryConvertCustomInput` and `ConvertAbsentInput` to `TryConvertAbsentInput`.
Only the hook names differ; the content and the warnings are the same.

To create from a name instead of the value, implement the `ConvertCustomInput` partial hook.
`TryCreateFrom` / `CreateFrom` consult it ahead of the ordinary conversion, on every call shape: the generic import path and a call spelled with the concrete type name alike.
Set the result to claim the value; anything left null falls through to the ordinary conversion, which keeps `2` working.
For the fixed one-string-per-instance case, the declarative `InputText` above does the same without a hook, and the hook is for matching that needs logic.

```csharp
static partial void ConvertCustomInput(object raw, IFormatProvider? provider, ref ModeValue? result)
{
    if (raw is string name)
    {
        result = GetList().FirstOrDefault(x => x.ModeName == name);
    }
}
```

The generic import code from [Creating from a raw value](#creating-from-a-raw-value-csv-and-spreadsheet-imports) (`ReadCell<ModeValue>`) now accepts both `"Edit"` and `2`.
A hand-written value object implements the interface hook `TryConvertCustomInput` directly, per the mapping above.
In either form, do not call `TryCreateFrom` / `CreateFrom` from inside, because they consult the hook and the call would recurse.
Do not throw either: `TryCreateFrom` reports failures through its return value, so an exception would ride straight through that contract.

Implement the hook only, never `TryCreateFrom` itself, on generated and hand-written types alike.
Re-implementing `TryCreateFrom` compiles, but a call spelled with the concrete type name binds to the shared base implementation and silently skips it on that call shape, which is exactly why the extension point is the hook.

An absent input (`null`, `DBNull`, an empty string) never reaches `ConvertCustomInput`, because `TryCreateFrom` answers "success with a null result" before consulting it.
A type whose notation writes one of its values as a blank, such as a flag written as a mark or nothing, claims the blank half of that notation through the `ConvertAbsentInput` partial hook instead.
A hand-written type implements the interface hook `TryConvertAbsentInput` directly, the same split as above, and for a fixed blank-means-this-instance rule the declarative `ClaimsAbsent` above does the same, with the hook winning when both are present.
The culture is passed for symmetry, but an absent input carries no text, so implementations usually ignore it.

```csharp
// The notation writes the flag as "○" or a blank cell: ConvertCustomInput claims the mark,
// and ConvertAbsentInput claims the blank - imported as False instead of null
static partial void ConvertAbsentInput(IFormatProvider? provider, ref MarkValue? result) =>
    result = False;
```

The hook applies to `TryCreateFrom` / `CreateFrom` only.
An edit model's blank input leaves the confirmed value null and is reported by its required check, and a database NULL reads back as a null property.
The hook decides what a blank import cell means, not what null means everywhere.
The warnings above apply unchanged: never call `TryCreateFrom` / `CreateFrom` from inside, and do not let an exception escape.

`TryCreateFrom` / `CreateFrom` consult the input in this order:

```mermaid
flowchart TD
  raw["The value passed to TryCreateFrom / CreateFrom"] --> blank{"Is it absent (null / DBNull / an empty string)?"}
  blank -- "Yes" --> ab{"Does ConvertAbsentInput (hook) claim it?"}
  ab -- "Claims it" --> r1["The instance the hook returned"]
  ab -- "Does not" --> ca{"Is a field declared with ClaimsAbsent?"}
  ca -- "Yes" --> r2["That instance"]
  ca -- "No" --> nul["Success with null"]
  blank -- "No" --> cu{"Does ConvertCustomInput (hook) handle it?"}
  cu -- "Handles it" --> r3["The instance the hook set"]
  cu -- "Does not" --> it{"Is it a string that exactly matches an InputText?"}
  it -- "Yes" --> r4["That instance"]
  it -- "No" --> conv["Ordinary conversion, then the same validation as TryCreate"]
```

### Validation rules you can call yourself

The rules the generated `ValidateCore` runs are public static methods on the fixed infra, and so are four more that no column declaration can express.
Call them from `OnValidate`.
Each one takes the error list by reference and possibly unallocated, so a value that passes still allocates nothing.

```csharp
public sealed partial class ContactMailValue
{
    static partial void OnValidate(string value, ref List<string>? errors) =>
        ValueObjectStringRules.ValidateEmailAddress(value, DisplayName, ref errors);
}

public sealed partial class ProductCodeValue
{
    static partial void OnValidate(string value, ref List<string>? errors)
    {
        // ASCII letters and digits, plus the two symbols this code allows
        ValueObjectStringRules.ValidateAsciiAlphanumeric(value, "-_", DisplayName, ref errors);
    }
}

public sealed partial class QuantityValue
{
    static partial void OnValidate(int value, ref List<string>? errors)
    {
        ValueObjectNumberRules.ValidateRange(value, 1, 999, DisplayName, ref errors);   // closed interval
        ValueObjectNumberRules.ValidateMaxDigits(value, 3, DisplayName, ref errors);    // sign not counted; 0 is one digit
    }
}
```

| Rule | What it rejects |
|---|---|
| `ValueObjectRules.ValidateRequired(value, displayName, ref errors)` | `null`. Returns false so the caller can stop, because every rule after it dereferences the value |
| `ValueObjectStringRules.ValidateMaxLength(value, maxLength, displayName, ref errors)` | Longer than the limit in UTF-16 code units (`string.Length`). A database may count differently, as Oracle's BYTE semantics do |
| `ValueObjectStringRules.ValidateAsciiAlphanumeric(value, allowedSymbols, displayName, ref errors)` | Anything but ASCII letters and digits, plus the characters in `allowedSymbols` (pass `""` for none). A full-width letter or digit is rejected |
| `ValueObjectStringRules.ValidateAsciiAlphanumeric(value, displayName, ref errors)` | Anything but ASCII letters and digits; no symbols at all |
| `ValueObjectStringRules.ValidateAsciiVisible(value, displayName, ref errors)` | Anything outside the printable ASCII range U+0021 to U+007E: a space, a control character, a full-width character, half-width katakana, an emoji |
| `ValueObjectStringRules.ValidatePattern(value, pattern, displayName, ref errors)` | A value the `Regex` does not match as a whole: the first match has to start at the beginning and reach the end. Write the pattern anchored (`^...$` or `\A...\z`); see below |
| `ValueObjectStringRules.ValidateEmailAddress(value, displayName, ref errors)` | Text that is not shaped like an address: exactly one `@`, a non-empty part on each side, no whitespace. Deliberately not RFC 5322. `MailAddress` is not used either, because it also parses the `Name <a@b>` form |
| `ValueObjectNumberRules.ValidateMaxDigits(value, maxDigits, displayName, ref errors)` | An integer written with more digits than the limit (the sign does not count; zero is one digit) |
| `ValueObjectNumberRules.ValidateRange(value, minimum, maximum, displayName, ref errors)` | A value outside the closed interval; any `IComparable<T>`, so dates work too |
| `ValueObjectDecimalRules.Validate(value, precision, scale, displayName, ref errors)` | More decimal places than `scale`, or more integer digits than `precision - scale`. Never rounds; trailing zeros count toward the scale |

`ValidatePattern` judges by the first match the pattern finds, so write the pattern for the whole value.
Without anchors, an alternation such as `a|ab` rejects `ab`, because its first match is `a`; `^(?:a|ab)$` accepts it.
A match that stops before the end is rejected too, including the one `$` finds just before a trailing line break.
Build the `Regex` once with `[GeneratedRegex]`; there is no overload that takes the pattern as a string.
A timeout declared on the pattern is not caught: the `RegexMatchTimeoutException` comes out of `Create` rather than becoming a validation error.
The default message does not show the pattern; `ValueObjectValidationMessages.PatternMismatch` receives it, so a replacement can describe each pattern in its own words.

## partial extension points

Every generated class offers two ways to customize messages and display names, and the rule is the same across every static class and every generation mode (inline or package-reference).

- **Bulk**: replace a static settable `Func` on the fixed infra at app startup.
  It applies everywhere.
- **Per-type**: branch inside the replacement you installed.
  Every value object message takes the value object's display name as its first argument, every edit model message takes the confirmed-value property name, and `GeneratedDisplayNames.Resolve` takes the member name, so one replacement covers both the "all types" case and the "this type only" case.

```csharp
// Bulk, at startup: localize messages, and stop using descriptions for display names
ValueObjectValidationMessages.ValueRequired = static _ => "値を入力してください。";
EditModelMessages.Required = static (_, displayName) => $"{displayName}は必須です。";
GeneratedDisplayNames.Resolve = static (name, _) => name;   // ignore descriptions; use the member name
```

```csharp
// Per-type display name: branch on the member name the resolver is given.
// nameof keeps the branch compiling against the generated code, so a renamed column is a build error.
GeneratedDisplayNames.Resolve = static (memberName, description) =>
    memberName == nameof(CustomerEntity.Name) ? "Full name" : description ?? memberName;

// Per-type message: branch on that type's own DisplayName, which follows the resolver above.
ValueObjectValidationMessages.MaxLengthExceeded = static (displayName, maxLength, actualLength) =>
    displayName == NameValue.DisplayName
        ? $"A name is at most {maxLength} characters ({actualLength} given)."
        : $"Enter at most {maxLength} characters. (currently {actualLength} characters)";
```

```csharp
public sealed partial class NameValue
{
    // Additional validation (called after the auto-generated validation). The list arrives unallocated;
    // allocate it only when adding the first violation, so a value that passes allocates nothing.
    static partial void OnValidate(string value, ref List<string>? errors)
    {
        if (value.Contains(' '))
        {
            (errors ??= new List<string>()).Add("Whitespace is not allowed.");
        }
    }
}
```

```csharp
// Per-property message tweak: the resolver receives the confirmed-value property name first,
// so a branch can be written with nameof and stops compiling if that property is renamed away.
EditModelMessages.ParseFailed = static (propertyName, displayName, inputValue, typeName) =>
    propertyName == nameof(CustomerEditModel.Age)
        ? $"'{inputValue}' is not a valid age."
        : $"'{inputValue}' cannot be converted to {typeName}.";
```

The replacements live on three static classes.
In package-reference mode, all three ship inside the `QuickER.Runtime` package.

| Static class | Members | First argument |
|---|---|---|
| `ValueObjectValidationMessages` | `MaxLengthExceeded` / `ScaleExceeded` / `PrecisionExceeded` / `ValueRequired` / `DigitsExceeded` / `OutOfRange` / `InvalidCharacters` / `InvalidEmailAddress` / `InputNotConvertible` / `ValueNotDeclared` | The display name |
| `EditModelMessages` | `Required` / `StoredKeyEdited` / `ParseFailed` / `DuplicateValue` / `JoinValueObjectErrors` | The confirmed-value property name, or the list of them, on the first four |
| `GeneratedDisplayNames` | `Resolve` | The member name (it resolves the display name of entities, edit-model properties, and value objects alike) |

The per-type partials are `OnValidate` on a value object, plus `GetDefinedInstance` / `ConvertCustomInput` covered above.
An edit model has the semantic hooks only (`OnValidate`, `OnBeginEdit` / `OnEndEdit` / `OnCancelEdit`, `On{Property}Changing` / `Changed`, and `CollectViewOnlyColumns` for [view-only items](code-generation-saving.md#view-only-items)), since wording and display names are resolved centrally.
Without value objects, a string column named `property` gets a hook called `OnPropertyChanged(string? value)`, so `OnPropertyChanged("Total")` in your partial calls that hook and raises no change notification.
In such an edit model, write `base.OnPropertyChanged("Total")` to raise it.
An entity has none, for the same reason.

An entity's `DisplayName` is resolved through `GeneratedDisplayNames.Resolve`, which receives the runtime class name and the table description, so branch on the class name there to substitute one (`static (memberName, description) => memberName == nameof(CustomerEntity) ? "Customer" : description ?? memberName;`).
The default resolver prefers the table description, so writing the display name into the diagram is often all it takes.

A value object's display string `DisplayValue` (virtual) can also be overridden.
Value objects implement `IFormattable` as well: `price.ToString("N2")`, and the culture-taking overload, formats the underlying value.
A format specifier in string interpolation, `string.Format`, or a WPF binding's StringFormat reaches the underlying value the same way.
Without a format specifier the result is always `ToString()`, so an override of `ToString()` (a handwritten one, or the Base64 form of binary value objects) also governs unformatted interpolation.
The same applies when the underlying value is not formattable (a string, a byte array, a bool): the format is ignored.
`DisplayValue` is the type's own display form, and `ToString(format)` renders whatever format the caller asks for.

## Extending the generated base classes

Every base the generated code inherits or implements comes in two layers, across entities, edit models, value objects, repository contracts, backend implementations, and mappers.

- **`*Core`**: the fixed runtime, which holds the implementation.
  It is emitted inline by default and ships inside the `QuickER.Runtime*` packages under `--use-runtime-packages`.
- **The plainly named type**: a `partial` that QuickER emits as source, alongside the per-type code, in every output mode (`EntityBase`, `EditModelBase<TSelf>`, `ValueObjectBase<TSelf, TValue>`, `ValueObjectStringBase<TSelf>`, `IValueObject`, `IRepository<TEntity, TKey>`, `SqlServerRepository<TEntity, TKey>`, `MapperBase<TEntity, TEditModel>`, and so on).
  This is the surface you extend.

The three diagrams below show these layers for value objects, for entities, edit models, and mappers, and for repositories.
Each box carries a stereotype.
`<<runtime>>` is a type of the fixed runtime, `<<extension>>` is a plainly named `partial` you can extend, and `<<generated>>` is a type generated for each table or column.
A box without a stereotype is a .NET type.
The arrows come in four kinds.
A solid line ending in a hollow triangle points from a type to the class or interface it inherits, and a dotted line ending in a hollow triangle points from a class to an interface it implements.
A dotted arrow labelled with a type parameter points to that parameter's constraint, and a solid arrow labelled with a name points from a type to the type of its property of that name.
The per-table types are examples for a `customers` table.

Value objects.
A generated value object implements `New` and `ValidateCore` of `IValueObject<TSelf, TValue>` explicitly (`NameValue` implements them for `IValueObject<NameValue, string>`).

<!-- class-diagram: value-objects -->
```mermaid
classDiagram
class IValueObjectCore {
  <<runtime>>
}
class IValueObjectOfSelf["IValueObject#lt;TSelf#gt;"] {
  <<runtime>>
}
class IValueObjectOfSelfValue["IValueObject#lt;TSelf, TValue#gt;"] {
  <<runtime>>
  New(TValue value)$ TSelf
  ValidateCore(TValue value, errors)$
}
class IStringMatchValueObject~TSelf~ {
  <<runtime>>
}
class ValueObjectBaseCore~TSelf, TValue~ {
  <<runtime>>
}
class IValueObject {
  <<extension>>
}
class ValueObjectBase~TSelf, TValue~ {
  <<extension>>
}
class ValueObjectOrderedBase~TSelf, TValue~ {
  <<extension>>
}
class ValueObjectDateTimeBase~TSelf~ {
  <<extension>>
}
class ValueObjectStringBase~TSelf~ {
  <<extension>>
}
class ValueObjectBooleanBase~TSelf~ {
  <<extension>>
}
class ValueObjectBinaryBase~TSelf~ {
  <<extension>>
}
class ValueObjectGuidKeyBase~TSelf~ {
  <<extension>>
}
class NameValue {
  <<generated>>
  New(string value)$ NameValue
  ValidateCore(string value, errors)$
}
IValueObjectCore <|-- IValueObjectOfSelf
IValueObjectOfSelf <|-- IValueObjectOfSelfValue
IValueObjectCore <|-- IValueObject
IValueObjectCore <|.. ValueObjectBaseCore
ValueObjectBaseCore <|-- ValueObjectBase
IValueObject <|.. ValueObjectBase
ValueObjectBase <|-- ValueObjectOrderedBase
ValueObjectOrderedBase <|-- ValueObjectDateTimeBase
ValueObjectBase <|-- ValueObjectStringBase
ValueObjectBase <|-- ValueObjectBooleanBase
ValueObjectBase <|-- ValueObjectBinaryBase
ValueObjectBase <|-- ValueObjectGuidKeyBase
IStringMatchValueObject <|.. ValueObjectStringBase
ValueObjectStringBase <|-- NameValue
IValueObjectOfSelfValue <|.. NameValue
```

Entities, edit models, and mappers.
`CustomerMapper` derives from `MapperBase<CustomerEntity, CustomerEditModel>`, and the `Orders` property of `CustomerEditModel` holds the child rows as an `EditModelCollection<OrderEditModel>`.

<!-- class-diagram: entity-edit-model-mapper -->
```mermaid
classDiagram
class EntityBaseCore {
  <<runtime>>
}
class EntityBase {
  <<extension>>
}
class CustomerEntity {
  <<generated>>
}
class ICustomerColumns {
  <<generated>>
}
class INotifyPropertyChanged
class INotifyDataErrorInfo
class IEditableObject
class EditModelBaseCore {
  <<runtime>>
}
class EditModelBaseCoreOfSelf["EditModelBaseCore#lt;TSelf#gt;"] {
  <<runtime>>
}
class EditModelBase~TSelf~ {
  <<extension>>
}
class IEditModelRepositoryChecks~TRepository~ {
  <<runtime>>
}
class CustomerEditModel {
  <<generated>>
}
class ObservableCollection~T~
class EditModelCollection~T~ {
  <<runtime>>
}
class MapperBaseCore~TEntity, TEditModel~ {
  <<runtime>>
}
class MapperBase~TEntity, TEditModel~ {
  <<extension>>
}
class CustomerMapper {
  <<generated>>
}
EntityBaseCore <|-- EntityBase
EntityBase <|-- CustomerEntity
ICustomerColumns <|.. CustomerEntity
INotifyPropertyChanged <|.. EditModelBaseCore
INotifyDataErrorInfo <|.. EditModelBaseCore
IEditableObject <|.. EditModelBaseCore
EditModelBaseCore <|-- EditModelBaseCoreOfSelf
EditModelBaseCoreOfSelf <|-- EditModelBase
EditModelBase <|-- CustomerEditModel
IEditModelRepositoryChecks <|.. CustomerEditModel
ICustomerColumns <|.. CustomerEditModel
ObservableCollection <|-- EditModelCollection
EditModelBaseCore <.. EditModelCollection : T
EditModelCollection <-- CustomerEditModel : Orders
MapperBaseCore <|-- MapperBase
MapperBase <|-- CustomerMapper
EntityBaseCore <.. MapperBaseCore : TEntity
EditModelBaseCore <.. MapperBaseCore : TEditModel
```

Repositories.
The five implementation bases, one per engine, share no common parent.
In this example `CustomerRepository` is the SQLite one, and `HttpCustomerRemoteRepository` is the HTTP client of the remote surface.

<!-- class-diagram: repositories -->
```mermaid
classDiagram
direction RL
class IRemoteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class IRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class IRemoteRepository~TEntity, TKey~ {
  <<extension>>
}
class IRepository~TEntity, TKey~ {
  <<extension>>
}
class ICustomerRemoteRepository {
  <<generated>>
}
class ICustomerRepository {
  <<generated>>
}
class SqlServerRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class SqliteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class EfCoreRepositoryCore~TEntity, TKey, TContext~ {
  <<runtime>>
}
class InMemoryRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class HttpRemoteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class SqlServerRepository~TEntity, TKey~ {
  <<extension>>
}
class SqliteRepository~TEntity, TKey~ {
  <<extension>>
}
class EfCoreRepository~TEntity, TKey, TContext~ {
  <<extension>>
}
class InMemoryRepository~TEntity, TKey~ {
  <<extension>>
}
class HttpRemoteRepository~TEntity, TKey~ {
  <<extension>>
}
class CustomerRepository {
  <<generated>>
}
class HttpCustomerRemoteRepository {
  <<generated>>
}
IRemoteRepositoryCore <|-- IRepositoryCore
IRemoteRepositoryCore <|-- IRemoteRepository
IRepositoryCore <|-- IRepository
IRemoteRepository <|-- IRepository
IRemoteRepository <|-- ICustomerRemoteRepository
ICustomerRemoteRepository <|-- ICustomerRepository
IRepository <|-- ICustomerRepository
IRepositoryCore <|.. SqlServerRepositoryCore
IRepositoryCore <|.. SqliteRepositoryCore
IRepositoryCore <|.. EfCoreRepositoryCore
IRepositoryCore <|.. InMemoryRepositoryCore
IRemoteRepositoryCore <|.. HttpRemoteRepositoryCore
SqlServerRepositoryCore <|-- SqlServerRepository
SqliteRepositoryCore <|-- SqliteRepository
EfCoreRepositoryCore <|-- EfCoreRepository
InMemoryRepositoryCore <|-- InMemoryRepository
HttpRemoteRepositoryCore <|-- HttpRemoteRepository
SqliteRepository <|-- CustomerRepository
ICustomerRepository <|.. CustomerRepository
HttpRemoteRepository <|-- HttpCustomerRemoteRepository
ICustomerRemoteRepository <|.. HttpCustomerRemoteRepository
```

Because the extension surface is always source, the same `partial` compiles whether the runtime is inlined or referenced as a package.
**Turning `--use-runtime-packages` on or off never makes you rewrite an extension.**
Writing a `partial` against a `*Core` type is the one thing that does not carry over, since those are compiled assembly types in package-reference mode.

The per-type classes at the bottom of each chain (entities, edit models, value objects, mappers, repository implementations) are `sealed`.
Extend one type through its own `partial` class, and every type through the plainly named base; deriving from a generated class is not supported.
`QuickErDbContext` is the exception: it is not sealed, so you can derive from it to add configuration or build a test double.

What each extension surface reaches and what you can add to it:

| Extension surface | Reaches | What you can add | Kind |
|---|---|---|---|
| `EntityBase` | Every entity | Members and interfaces (an added property is not a column) | Class |
| `EditModelBase<TSelf>` | Every edit model | Members and interfaces (can refer to `TSelf`) | Class |
| `ValueObjectBase<TSelf, TValue>` | Every value object | Members (can refer to `Value` and `TSelf`) | Class |
| The class for each value shape (`ValueObjectStringBase<TSelf>` and so on) | The value objects of that shape | Members | Class |
| `IValueObject` | Every value object | Members with a default implementation, and interfaces | Interface (marker) |
| `IRepository<TEntity, TKey>` | Every repository (the full surface) | Members with a default implementation only | Interface |
| `IRemoteRepository<TEntity, TKey>` | Every repository (the remote surface) | Members with a default implementation only | Interface |
| The backend implementation bases (five) | The repositories of that engine only | Shared `protected` helpers and the like | Class |
| `MapperBase<TEntity, TEditModel>` | Every mapper | Members | Class |

### Adding members to every entity or edit model

Put the file in the same namespace as the generated types (`{RootNamespace}.Entities` in split output; the entity extension surface lands in the domain layer and the edit model one in the presentation layer under `--layered-output`).

```csharp
public interface IAuditable
{
    string AuditLabel { get; }
}

// Reaches every generated entity in the diagram.
public partial class EntityBase : IAuditable
{
    public string DescribeRow() => $"{GetType().Name}/{RowState}";

    string IAuditable.AuditLabel => $"{DisplayName} ({RowState})";
}
```

`EditModelBase<TSelf>` works the same way and additionally sees the concrete type through `TSelf`.
Repeat the type parameter list on your part (`public abstract partial class EditModelBase<TSelf>`); constraints may be omitted, because the generated part already declares them.

The edit model surface is the generic layer alone.
The non-generic plumbing underneath it is typed as the runtime base, so a reference it hands back does not see a member you added, the untyped `ParentModel` for one, and reaching it needs a cast to the concrete edit model.
Concrete edit models generate a typed `ParentModel` that hides the untyped one wherever the type of the parent that owns the row in graph save is unambiguous (see [Children the graph save does not follow](code-generation-saving.md#children-the-graph-save-does-not-follow)), so this comes up mainly in code written against the base.

A read-write instance property added to the `EntityBase` partial is **not a column** for the QuickER repositories, the in-memory store, and the value comparisons.
A property is a column only when it carries `[Column]`, which the generator puts on every generated column property.
An added property therefore stays out of the SQL statements, out of `HasSameValues`, and out of the column copy the in-memory store makes.
A `Query()` predicate that references one fails on the SQL dialect backends with `NotSupportedException` rather than emitting a column that does not exist; the in-memory backend evaluates the predicate as ordinary C#.

Two paths look at the public properties themselves and need their own opt-out.
The JSON path (`ToJson`, `Clone`, and the remote transfer) is kept out with `[JsonIgnore]`.
EF Core maps every public read-write property including inherited ones, so under `GenerateEfCoreRepositories` an added property needs `[NotMapped]`.

To make an added property a column, give it the standard `[Column("<an existing column>")]`.
That is the opt-in, and the name has to be a column the table really has but **no generated property already maps**.
Naming a column a generated property covers puts the same column into the statements twice and fails at the database.

### Adding a member or an interface to every value object

`IValueObject` is the marker every value object implements, so it is the single place that reaches all of them regardless of value shape.

```csharp
// Injecting an interface with a default implementation means no value object writes anything itself.
public partial interface IValueObject : IAuditable
{
    string IAuditable.AuditLabel => $"{DisplayValue}";
}

// Extension methods on the marker reach all of them for the same reason.
public static class ValueObjectExtensions
{
    public static bool IsBlank(this IValueObject value) => value.UnderlyingValue is null or "";
}
```

`ValueObjectBase<TSelf, TValue>` is the class-side counterpart.
Every value object derives from it whatever its value shape, so a member added there reaches all of them, and unlike the marker it can see `Value` and `TSelf`.
Repeat the type parameter list on your part (`public partial class ValueObjectBase<TSelf, TValue>`); constraints may be omitted, because the generated part already declares them.

To reach one shape only, every string value object say, put the member on that shape's class instead (`public abstract partial class ValueObjectStringBase<TSelf> { … }`).
Those classes are generated as well, and each of them is a `partial` you may extend.

The two surfaces play different roles.
The class root `ValueObjectBase<TSelf, TValue>` is where members normally go: it is typed, and a variable of a concrete type such as `NameValue` sees it directly.
The `IValueObject` partial suits two things.
One is a default implementation that individual value objects may override with an explicit implementation, for code that handles value objects through the `IValueObject` type; the `IAuditable` example above is exactly that shape.
The other is making every value object implement an interface you use in a constraint or a DI registration.
A default interface implementation is only callable through a variable of the interface type, and a `NameValue` variable does not see it, so put anything you want to call from the concrete type on the class root.

**The generic contracts `IValueObject<TSelf>` and `IValueObject<TSelf, TValue>` are not extension surfaces**, and neither is `IStringMatchValueObject<TSelf>`.
The first two are the static-factory contract; the third is how each engine's query translator recognises the substring match of a string value object.
All three live in the runtime, so a `partial` written against them is a `partial` against a package type in package-reference mode.
Extend the non-generic `IValueObject` marker or the generated classes instead.

### Adding a member to every repository (the contract side)

`IRepository<TEntity, TKey>` is the full-featured surface every generated `I{Entity}Repository` inherits, and `IRemoteRepository<TEntity, TKey>` is the remote surface, limited to operations that cross a network boundary.
Both are extension surfaces, so a member with a default implementation added there is callable through any repository reference you resolve from DI.
That holds whatever the entity, and whatever the backend behind it: the QuickER engines, EF Core, in-memory, or the HTTP client.

```csharp
// Reaches every repository in the diagram.
public partial interface IRepository<TEntity, TKey>
{
    async Task<TEntity> GetRequiredAsync(TKey id, CancellationToken cancellationToken = default) =>
        await GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"{typeof(TEntity).Name} '{id}' was not found.");
}
```

```csharp
ICustomerRepository customers = provider.GetRequiredService<ICustomerRepository>();
var customer = await customers.GetRequiredAsync(1);
```

**Only members that carry a default implementation may be added.**
A member without a body breaks every generated repository implementing that interface, because QuickER does not generate an implementation for it.

Default implementations dispatch virtually, so they keep working when a repository is wrapped in a decorator.
The `GetByIdAsync` call inside `GetRequiredAsync` above is an interface call on `this` and lands on whatever the decorator supplies.

`IRepository<TEntity, TKey>` also inherits the remote surface `IRemoteRepository<TEntity, TKey>`.
A member added to the remote surface is visible through the full-featured one as well, and additionally through code that depends on `I{Entity}RemoteRepository` alone, the HTTP client implementations included.
Put members that need expression-tree queries or raw SQL on the full-featured surface, and members that only need CRUD and save on the remote one.

### Adding a member to a backend repository base (the implementation side)

The per-backend repository bases are extension surfaces too: `SqlServerRepository<TEntity, TKey>`, `SqliteRepository<TEntity, TKey>`, `EfCoreRepository<TEntity, TKey, TContext>`, `InMemoryRepository<TEntity, TKey>`, and `HttpRemoteRepository<TEntity, TKey>`.
They are five independent branches with no shared parent, since their implementations differ all the way down.
A member added to one therefore reaches only that engine's repositories, and a solution using several engines adds it once per engine it uses.

What fits here is a `protected` helper shared by the handwritten `partial` of each `{Entity}Repository`, such as the manual implementations of named queries.
It removes the duplication without widening the surface callers see.

```csharp
public abstract partial class SqlServerRepository<TEntity, TKey>
{
    /// <summary>Boilerplate the manual query implementations share (called from each {Entity}Repository partial).</summary>
    protected Task<int?> CountBySqlAsync(string sql, object? parameters = null) =>
        ExecuteScalarSqlAsync<int?>(sql, parameters);
}
```

### Adding a member to every mapper

`MapperBase<TEntity, TEditModel>` is the base of every generated `{Entity}Mapper`, and an extension surface as well.
Repeat the type parameter list on your part (`public partial class MapperBase<TEntity, TEditModel>`); constraints may be omitted, because the generated part already declares them.

### Which surfaces have an interface, and which do not

Among the extension surfaces, only the repository contracts (`IRepository` / `IRemoteRepository`) and the value object marker (`IValueObject`) are interfaces.
Repositories are reached through an interface to begin with, and value objects need one non-generic type to gather an open generic root (`ValueObjectBase<TSelf, TValue>`) under.
Entities, edit models, and mappers are single implementations held as concrete classes, so QuickER declares no interface for them; extend the class `partial` instead.
