# Saving: edit models, graph save, hooks, and pre-checks

*English | [日本語](code-generation-saving.ja.md)*

This page is part of [Using the generated code](code-generation.md) and covers the following sections.

- [Edit model save workflow](#edit-model-save-workflow)
- [Graph save (save parent and children in one call)](#graph-save-save-parent-and-children-in-one-call)
- [Save hooks (`ISaveHook`)](#save-hooks-isavehook)
- [Uniqueness pre-check (`CheckUniquenessAsync`)](#uniqueness-pre-check-checkuniquenessasync)
- [Reference pre-check (`CheckReferencesAsync`)](#reference-pre-check-checkreferencesasync)

## Edit model save workflow

An edit model is what the screen binds to; the entity is what gets saved.
The mapper moves values between them, and the round trip is always the same four steps:

```mermaid
sequenceDiagram
  participant App as Application
  participant UI as Screen
  participant EM as EditModel
  participant Map as Mapper
  participant Repo as Repository
  App->>Repo: 1. GetByIdAsync
  Repo-->>App: Entity
  App->>Map: CreateEditModel(entity)
  Map-->>App: EditModel
  UI->>EM: 2. Write BindingXxx (converted to committed values)
  App->>EM: 3. Validate()
  App->>Map: 4. ApplyToEntity(editModel, entity, includeRemoved: true)
  App->>Repo: SaveAsync(entity)
  App->>Map: AcceptSaved(editModel, entity)
```

```csharp
var mapper = new CustomerMapper();

// 1. Fetch, and turn the entity into an edit model (loading is lossless)
var entity = await customers.GetByIdAsync(1);
var editModel = mapper.CreateEditModel(entity!);

// 2. The screen writes the BindingXxx strings; each one commits to the typed value
editModel.BindingName = "Alice";
editModel.Orders[0].BindingAmount = "1200";

// 3. Validate the whole graph (required inputs, conversion failures, duplicates among siblings)
if (!editModel.Validate())
{
    foreach (var error in editModel.CollectErrors())
    {
        Console.WriteLine($"{error.Path}.{error.Property}: {error.Message}");
    }

    return;
}

// 4. Write the committed values back and save (pass includeRemoved: true when saving)
mapper.ApplyToEntity(editModel, entity!, includeRemoved: true);
await customers.SaveAsync(entity!);

// The save succeeded, so take its result back into the edit model
mapper.AcceptSaved(editModel, entity!);
```

For a brand-new row, build the entity instead of applying to one.
Use `mapper.CreateEntity(editModel, includeRemoved: true)`, or `CreateEntities(collection, includeRemoved: true)` for a whole collection.
After the save, pass the same edit model and entity, or the same collection and entities, to `AcceptSaved`:

```csharp
var newEntity = mapper.CreateEntity(newModel, includeRemoved: true);
await customers.SaveAsync(newEntity);
mapper.AcceptSaved(newModel, newEntity);

var entities = mapper.CreateEntities(editModels, includeRemoved: true);
await customers.SaveAsync(entities);
mapper.AcceptSaved(editModels, entities);
```

**`AcceptSaved` takes the outcome of the save back into the edit model.**
It looks at each entity the mapper built, and at its state after the save:

- A row the save wrote has its column values read back from the entity and becomes Unchanged.
  That brings back the new row version, values the database produced that the backend wrote back to the entity, and values a Before hook set, such as a key.
  The next save then updates the right row with the right version.
  Child collections are not rebuilt, so the screen's selection stays.
- An excluded unbounded binary column depends on the repositories you generate.
  Without the EF Core repositories, it is read back as not fetched, and the entity's column is set back to not fetched too, so the next save of either one leaves the stored blob alone.
  With the EF Core repositories, which read and write every column, the edit model keeps the blob it holds, and the next EF Core save writes it.
  When the QuickER repositories are generated alongside them, a QuickER save of an edit model that holds a blob is refused by the update guard; fetch the row again before that save, or write the column with raw SQL.
- A row a Save hook skipped keeps its state and its values, so the next save tries it again.
- A row that is not part of the save you pass keeps its state and its deletion tracking.
  When you save rows one at a time, the others keep waiting for their own save.
- A child deletion a hook skipped stays pending: a `Remove()` row stays in the deletion tracking, and a `MarkRemoved()` row stays in the collection.
  A single cascade child stays `Removed` too, and the next save tries the deletion again.
- A deleted row is cleaned up as described in [Removing rows](#removing-rows-remove-versus-markremoved).
  A deleted root stays `Removed`, and so does a deleted single cascade child.
- A root whose deletion a hook skipped stays pending too, and the next save tries the deletion again.
  The record the save leaves on the entity tells whether the deletion ran, so there is no argument to pass.
- Only a row that a graph save deleted counts as deleted.
  When you delete a row marked for deletion with your own SQL, with `DeleteAsync` or through a repository you wrote, `AcceptSaved` leaves the deletion pending, so call `editModel.AcceptChanges()` instead.
  When you generate the entities and EditModels without a repository, every save is one you wrote, so this always applies.

**Changes made while the save runs stay pending.**
An edit, a `MarkRemoved()` or a `Remove()` made after the graph was built and before `AcceptSaved` is not part of that save.
Accepting the save keeps it, and the next save writes it.
An edited value survives the read-back and its row becomes Updated, unless `ShouldMarkUpdated` leaves every edited column out, as it does for an edit outside a save.
An input typed afterwards survives too when it converts to the current value, and so does one that cannot be converted, which keeps its conversion error.
An input that could not be converted when the graph was built stays too, with its conversion error.
The save wrote the value it had, and an input without a converted value has nothing to lose to.
An input that converts to a different value loses to the value: the value stays, and the input shows it again.
This happens when a Save hook wrote another value into the column, or when a later edit changed the value without changing the input.
A row marked afterwards stays `Removed`, and a row removed afterwards stays in the deletion tracking.
A value counts as edited when it differs from the value at the build, compared the way the property setter compares.
A `DateTimeOffset` with another offset counts as edited, even at the same instant.
A single cascade child that was swapped out after the build is accepted too, since the save wrote it.
A deletion undone after the build is the exception, since the save still deleted the row.
A row added back to its collection, or one whose `MarkRemoved()` a `CancelEdit` undid, becomes `Added` with the rows below it, and the next save inserts them again.
This holds for a root, a root collection, a child collection and a single cascade child alike, unless a hook skipped the deletion.

**Changes made to the entity after the save stay pending too.**
A value or a mark that an After hook or your own code puts on an entity the save kept moves to the edit model when you accept the save.
A row marked with `MarkUpdated()` becomes Updated, a row marked with `MarkRemoved()` becomes `Removed`, and the next save handles them.
When the screen changed the same row, the value of the screen stays, and a deletion mark stays whichever side set it.
When you save the same entity twice before accepting it, a row the second save skipped or failed on is still accepted as the row the first save wrote.
A row the save deleted is accepted as deleted, whatever `RowState` you give its entity afterwards.
If you put that row back on the screen, it becomes `Added` and the next save inserts it.
Only a row that another save wrote again before you accept is accepted as kept.

The edit model's own `AcceptChanges()` accepts the edit model without looking at the save.
Deleted rows stay `Removed`, and every other row becomes Unchanged, rows a hook skipped included; nothing is read back.
Use `AcceptSaved` after a save.

**`AcceptChanges()` throws while a deletion has not been built for a save.**
Accepting it would forget the pending deletion and leave the row in the database.
The `InvalidOperationException` names the row, and nothing is accepted.
`AcceptRemoved()` on a collection that has a parent does the same.

- When you save with your own SQL, write the entities built with `CreateEntity(editModel, includeRemoved: true)` first, and accept afterwards.
- The check covers only whether the deletion was built.
  Calling `AcceptChanges()` after a failed save accepts the changes and deletions that were not written.
- To empty a selection on screen, call `Clear()` instead.

**Loading, accepting or removing an edit model ends a row edit in progress.**
An edit model is an `IEditableObject`: a `DataGrid` row edit copies the values at `BeginEdit`, and `CancelEdit` puts the copy back.
`IsEditing` tells whether a row edit is in progress, and raises `PropertyChanged` when it changes.
A load (`ApplyToEditModel`), `AcceptSaved` for a row the save wrote, and `AcceptChanges()` end the row edit without restoring anything, since the copy no longer describes the row.
`AcceptSaved` for a row whose deletion was saved ends the row edits of that row and the rows below it the same way, since the save deleted them.
Taking a row out of its collection ends its row edit too: `Remove`, replacing it through the indexer, and `Clear`.
A `DataGrid` or a `CollectionView` cancels the edit of a row after removing it, and the cancel would otherwise undo the removal.
A `CancelEdit` that arrives afterwards does nothing.

**Loading into an edit model rebuilds its child collections.**
`mapper.ApplyToEditModel(entity, editModel)` replaces the previous collection instances with new ones.
That call is the load `CreateEditModel` performs, and it is also how a screen refreshes a model it already holds.
View state tied to the old instance goes with them, the selected item for one.
Event subscriptions on the old collection (CollectionChanged and the like) go with them too, so re-subscribe on the new instance.
The removals the collection was tracking for the next save go with them as well.
Reload only when discarding pending child edits is what you mean.

**Pass `includeRemoved: true` whenever the result is going to be saved.**
`includeRemoved` has no default: it is a required argument, so every call site states whether it is building a graph to save (`true`) or to display (`false`).
`false` is for display purposes, such as a report or a preview.
It leaves out the rows that are being tracked for deletion, so the resulting entity graph carries no deletions and the save silently keeps the rows the user removed.
`AcceptSaved` accepts the outcome of saving the last graph built with `includeRemoved: true`.
A build for display does not change which graph that is, but a second build for saving replaces the first.
Passing an entity other than the one last built for saving makes `AcceptSaved` throw `InvalidOperationException` and accept nothing.
Build the graph to save once, save it, then accept it.

### Removing rows: `Remove()` versus `MarkRemoved()`

Deleting a child row takes one of two forms, which differ only in where the row lives afterwards:

| Call | Where the row goes | Typical use |
|---|---|---|
| `collection.Remove(item)` | Out of the collection, into its deletion tracking (`RemovedItems`); the row is marked `Removed` | The row disappears from the screen |
| `item.MarkRemoved()` | Stays in the collection, marked `Removed` | The row stays on screen, struck through or greyed out, until the save |
| `collection.Clear()` | Everything leaves the collection and nothing is tracked for deletion; rows an earlier `Remove()` had set aside are restored to the state they held before removal and released | Rebuilding the list on screen (after a reload) |

Either way the row is deleted on save, as long as you passed `includeRemoved: true`, and either way only its key takes part in the delete.
Adding the very same instance back cancels the deletion tracking and restores the state the row had before it was removed.
A collection holds an instance once.
Adding an instance it already holds, or assigning one to another position, throws an `InvalidOperationException` and changes nothing, while assigning an element to its own position is allowed.
`AddRange`, `InsertRange` and the constructor check the whole list first, and refuse it without inserting anything when one of its instances is already held or listed twice.
An edit made while the row was out counts as it would on screen, here and in `Clear()`: a row that comes back `Unchanged` comes back `Updated` instead, so the next save writes the edit.

**The state of a row (`RowState`) moves like this:**

```mermaid
flowchart TD
  load(["Load"]) --> U
  make(["Create"]) --> A

  subgraph s1["The row is stored"]
    U["Unchanged"]
    M["Updated"]
    D["Removed<br/>marked with MarkRemoved()"]
    O["Removed<br/>taken out of its collection"]
  end

  subgraph s2["The row is not stored"]
    A["Added"]
    X["Removed<br/>dropped without a save"]
  end

  subgraph s3["The deletion was saved"]
    G["Removed"]
  end

  U -- "Change a value, move to another parent" --> M
  U & M -- "MarkRemoved()" --> D
  U & M -- "Remove()" --> O
  O -- "Put back into a collection" --> U & M
  A -- "MarkRemoved()" --> X
  X -- "MarkAdded()" --> A
  M & A -- "Accept the save" --> U
  D & O -- "Accept the save" --> G
  G -- "Add to a parent's collection, MarkAdded()" --> A
```

- Only the outcome of a save changes whether the row is stored.
  What you do on screen changes only whether it is to be deleted, whether it has changed, and which parent it is under.
- Calling `MarkAdded()`, `MarkUnchanged()` or `MarkRemoved()` on a row you took out of its collection does nothing.
  To cancel the deletion, put the row back into a collection.
  To insert it as a copy, put it back first and then call `MarkAdded()`.
- `MarkAdded()` and `MarkUnchanged()` both take the deletion mark off a new row, which is then a new row again.
  If you took the marked row out of its collection, call them after you add it to a collection.
  Called while the row is out, they do nothing: the row stays `Removed` in the collection you add it to, and the save does not insert it.
- A row whose deletion was saved stays `Removed` and is not saved, even when you change a value, call `MarkUnchanged()` or assign `RowState = RowState.Updated`.
  To write it again, add it back to a parent's collection or call `MarkAdded()`.

**A row of a self-referencing table cannot be put below itself.**
Making a row a child of itself, or of a row below it, throws an `InvalidOperationException` and changes nothing.
This holds for adding to a child collection, replacing an element, assigning a whole collection, and assigning a one-to-one child.
A row taken out with `Remove()` and not saved yet still counts as below its old parent, because the next save deletes it there, so swapping the two by removing the child and then putting the parent under it is refused as well.
After the refusal, the row you removed still waits to be deleted.
Adding the same instance back to its old collection cancels the deletion; saving without adding it back deletes the row and the rows below it.
To swap a row with one below it, load all the rows into one collection (`mapper.CreateEditModels(await repository.GetAllAsync())`), change the foreign key column, and save.

`Clear()` is the exception: it is a wipe of the display, not a delete, so it also **drops the deletions that were pending**.
Rows set aside by an earlier `Remove()` no longer reach the save.
Releasing the tracking list without restoring them would be worse: they would stay marked `Removed` with nothing left to undo it, and adding such an instance back would put a silent deletion target into the collection.
To delete every row, remove or mark each one rather than clearing.

A row that is about to be deleted contributes nothing but its key.
**Rows marked for deletion are therefore left out of `Validate()`, `CollectErrors()`, and the uniqueness checks**, both among the siblings and against the database, subtree and all.
An unfinished, unconvertible, or duplicate value on a row the user has deleted cannot block the save.
The mapper follows the same rule and skips a removed row's absent non-key values instead of requiring them.
The errors themselves stay registered on the row, so a per-row display (`HasErrors` / `GetErrors`, that is `INotifyDataErrorInfo`) keeps showing them, and putting the row back brings them straight back into the validation.

The cleanup after a confirmed save (`mapper.AcceptSaved` or `AcceptChanges()`) is automatic.

- Rows set aside by `Remove()` leave the deletion tracking, and rows left in the collection by `MarkRemoved()` leave the collection.
  Both stay `Removed`, and the next save leaves them out.
- The rows below them are gone from the database too, so they become `Removed` in whichever collection shows them.
  Rows set aside by `Remove()` below them leave the tracking as well, unless a hook skipped the deletion.
- Adding a deleted row back to a parent's collection makes it `Added` together with the rows below it, and the next save inserts them.
  A root and a single cascade child have no collection to leave, so call `MarkAdded()` on them.
  Descendants marked with `MarkRemoved()` are not inserted.
  Calling `MarkAdded()` on such a descendant afterwards inserts it together with the rows below it.
- Saving a deleted root again while it is still on screen neither writes nor deletes its row, even when someone else has inserted a row with the same key since.

A single cascade child is the one exception, because it has no collection to leave.
After its deletion is saved it stays on the navigation property, still `Removed`, and the next save leaves it out.
To delete a single cascade child, leave it on the property of its current parent, call `MarkRemoved()`, save, and assign null once the save is confirmed.
Assigning null first is not a deletion, and the row stays in the database.

**A new row removed before it was ever saved is simply dropped.**
It has no stored row to delete, so the mapper leaves it out of the entity graph, and its key does not need to be filled in.
Accepting the save takes it out of its collection.
A new row removed after it was built for a save, and before that save is accepted, is tracked for deletion until the acceptance, since the save may insert it.
If the save inserted it, it stays tracked and the next save deletes it; otherwise accepting drops it.
Under a row whose deletion was part of the save, nothing was inserted, so accepting drops it, even when a hook skipped that deletion.
If that save throws instead, the row stays in `RemovedItems` and keeps `HasChanges` true.
The next build for saving leaves it out, and accepting that save drops it.
A single cascade child of this kind stays on its navigation, still `Removed`, as above.
New rows below a dropped new row are `Removed` as well until you put that row back, so saving a list of order lines only does not insert them.

### Moving a row to another parent

Take a saved row out of its collection and add it to another parent's collection, and the save writes a move, not a deletion.
Change the foreign key column to the new parent's key as well.

```csharp
var line = from.OrderLines[0];

from.OrderLines.Remove(line);
to.OrderLines.Add(line);                  // the pending deletion is cancelled
line.BindingOrderId = to.BindingOrderId;  // the foreign key does not follow by itself
```

Adding the row first and removing it afterwards works too, and so does assigning it to another parent as a single cascade child.
Edits made while the row was out, and the children below it, stay as they are.

- If the foreign key still holds the old parent's key, the graph save throws a `SaveRefusedException` that names the row and both values, and writes nothing.
  The save writes the foreign key column, so letting the mismatch through would leave the screen and the database with different parents.
  The order of the steps does not matter.
  It throws as well when you set the old side of a single cascade child to null first, and when you move a row that refers to one parent through two foreign keys between that parent's two collections.
- For a row you loaded on its own instead of with its parent, or edited and saved on its own, a foreign key you forgot to change can go unreported.
  The edit model does not know which parent the row was under.
  When the save has no other change, nothing is saved and no exception is thrown, so always change the foreign key.
- A row you move back to its original parent returns to `Unchanged` when you did not change its foreign key and it has no other change.
  If you changed the foreign key, the row stays `Updated` even after you set the old value back.
- Dropping or deleting the new parent deletes the moved row too.
  When that parent was never saved, the row goes into the `RemovedItems` of its old parent, and saving the old parent deletes it (see [Dropping the parent a row moved to](#dropping-the-parent-a-row-moved-to)).
- A save with the row still in both collections is refused before anything is written.
  Remove it from the old collection, and it is saved as a move.
- Adding the row to a collection that has no parent, such as a list of removed rows on screen, leaves the deletion pending (see [Another collection that shows the same rows](#another-collection-that-shows-the-same-rows)).
- When the old parent is deleted too, save both at once or save the moved row first.
  Deleting the old parent first can make the database's cascade delete take the row before it has moved.

### Dropping the parent a row moved to

When you move a saved row under a new parent and then drop that parent without saving it, the moved row is deleted with it.

```csharp
var draft = new OrderEditModel();
customer.Orders.Add(draft);

from.OrderLines.Remove(line);
draft.OrderLines.Add(line);
customer.Orders.Remove(draft);  // line goes into from.OrderLines.RemovedItems
```

The save that includes the old parent (`from` in this example) deletes the row.
Putting the dropped parent back into its collection cancels that deletion.
If you loaded the same row into the old collection again, that copy stays and the moved row is let go.

**Emptying a collection is not a deletion.**
`Clear()` and replacing a whole collection only rebuild the screen.
To delete rows, call `Remove()` on each one before you drop the parent, or mark each one with `MarkRemoved()` and save.
In these cases the row stays in the database:

- After the move, you called `Clear()` on, or replaced, the collection of the old parent or of the dropped parent.
- You did not save the old parent, or its deletion had already been saved (except for rows the database's cascade delete took).
- You stopped using a new parent that was never in a collection.
- The edit model does not know the old parent, as for a row you loaded on its own, and you dropped the row with a parent that was never saved, or with one that left the screen after its deletion was saved.
  Under a stored parent, the row is deleted together with that parent.
- You moved a single cascade child to another parent and then dropped or deleted that parent.
  The row stays even when it is marked with `MarkRemoved()`.
- You swapped a parent and its child in a self-referencing table, so the old parent is now below the row.

When you loaded the same row again somewhere other than the old collection:

- In another parent's collection with its foreign key changed, the save is refused and names both.
- In a collection that only shows rows, the row is deleted from the database and stays visible in that collection.

### Another collection that shows the same rows

To show selected or filtered rows on screen, you can put the same rows into another collection as well.

```csharp
var selected = new EditModelCollection<OrderEditModel>(customer.Orders.Where(IsUrgent));

selected.Remove(order);  // only leaves the selection; it stays in customer.Orders
```

Which rows a save writes or deletes depends on the collection you save.
It saves the rows that collection shows and deletes the rows you removed from it.

- Saving `customer` does not delete a row you removed from `selected`.
  Saving `selected` itself deletes the rows you removed from `selected`.
- A new row you removed from `customer.Orders` is still inserted when you save `selected`, as long as `selected` holds it.
  If you save the selection, remove the row from it as well.
- A row that one save deleted stays in the other collection as `Removed`.
  Saving the other collection does not put it back into the database, and accepting that save takes the row out of that collection too.
  This is the same whether you accept the save with `mapper.AcceptSaved`, `AcceptChanges()`, or `AcceptRemoved()`.
- The rows below a deleted row are gone from the database too, so they become `Removed` in any other collection, such as a list of order lines only.
  Adding the row above back to a parent's collection, or calling `MarkAdded()` on it, turns them back to `Added`.
- To save the row again, add it back to a parent's collection, which inserts it together with the rows below it.
  For a row that is still in a collection that only shows it, call `MarkAdded()`.
- Call `AcceptChanges()` only after a save (see [Edit model save workflow](#edit-model-save-workflow)).
  To empty a selection, call `Clear()` instead.

For a row that has a parent, only the parent's collection changes its state (`RowState`).
A collection without a parent leaves the state alone, whether you add the row to it or remove it.
Putting the same row back in the same place (`list[i] = list[i]`, or assigning the same child again) changes neither its state nor a deletion another collection remembers.
Putting a row back into a collection undoes only the removal.
The state it had before, and the values edited while it was out, stay.

- A mark on a row that is in no collection does nothing, so mark the row for deletion after you put it back.
- A mark on a row that another collection still shows stays, also after you put the row back.
  A row you marked with `MarkRemoved()` is deleted by the next save.
  To keep it, call `MarkUnchanged()` after you put it back.
  Assign `RowState = RowState.Updated` instead to save the edited values too, and call `MarkAdded()` on a row that was never saved.
- A save refuses a stored row that you turned into `Added`, and a row that is not stored that you turned into `Updated`.
  Correct the state first, with `MarkUnchanged()` on a stored row or `MarkAdded()` on one that is not, and then mark the change or the deletion again.

The operations on the row itself, such as `RemoveFromParent()` and `MoveToNext()`, act on the collection that has a parent.
Without one, they act on the collection the row entered last, among those that still hold it.

- Once the row leaves that collection, they act on the one before it.
  If your application no longer references that earlier collection, `RemoveFromParent()` may return false.
- Call `Clear()` on a selection you are done with.
  A collection that tracks removed rows stays in memory while those rows are in use, until you call `Clear()` or accept a save.

### The primary key of a saved row

A primary key edited on screen cannot be saved once the row is stored.
`Validate()` returns false and puts an error on the input of that column.
Building with `includeRemoved: true` throws an `InvalidOperationException` that names the type, the column, the original value and the current one.

A save finds the row by its primary key, and `UPDATE` does not write the primary key columns.
Saving under the edited key would not change the key: it would overwrite or delete another row that has that key.

To save, do one of these:

- Restore the original key.
  Typing the string the screen showed after the load restores it.
  This also holds for a value whose surrounding whitespace the input conversion trims, such as a fixed-length string the database padded with spaces: the original key comes back with its spaces.
- Delete the row and add a new one with the new key.

The refusal covers every edit model whose row is stored, including a row marked for deletion, a row taken out with `Remove()` and a row set back to `Unchanged`.
In a composite key every column counts, and so does a difference only in letter case or only in the offset of a `DateTimeOffset`.
A difference only in surrounding whitespace does not count, since the input conversion trims it, except in a column where your override of the edit model's `CustomizeInputNormalization` keeps it.

The key of a new row, or of a row marked with `MarkAdded()`, can be changed freely.
A build for display (`includeRemoved: false`) refuses nothing.
`AcceptChanges()` takes the current key as the stored one without looking at a save, so do not call it after editing a key.
Changing the key of an entity directly and saving it without an edit model is not checked, since the original key is unknown.

Replace the message on the input through `EditModelMessages.StoredKeyEdited` (see [partial extension points](code-generation-extending.md#partial-extension-points)).

### View-only items

A screen sometimes needs an input that has no column in the table, such as a confirmation field.
Add it to the edit model's column table through the partial hook `CollectViewOnlyColumns`, and it is checked like a column.

```csharp
public sealed partial class CustomerEditModel
{
    private string? _confirmation;
    private string _bindingConfirmation = string.Empty;

    public string? Confirmation
    {
        get => _confirmation;
        internal set => SetProperty(ref _confirmation, value);
    }

    public string BindingConfirmation
    {
        get => _bindingConfirmation;
        set => SetTextInput(ref _bindingConfirmation, value);
    }

    static partial void CollectViewOnlyColumns(List<EditModelColumn<CustomerEditModel>> columns)
    {
        columns.Add(
            new(
                nameof(Confirmation),
                nameof(BindingConfirmation),
                IsRequired: true,
                IsRequiredWhenAdded: false,
                DisplayName: static () => "Confirmation",
                GetValue: static model => model.Confirmation,
                SetValue: static (model, value) => model.Confirmation = (string?)value,
                ToInput: static model => model.Confirmation ?? string.Empty,
                SetInput: static (model, input) => model.BindingConfirmation = input,
                GetInput: static model => model.BindingConfirmation
            )
        );
    }
}
```

The hook receives an empty list, so it can only add items after the columns; it cannot remove or reorder a column.
The base marks every item the hook adds with `EditModelColumn.IsViewOnly`, so an item needs no mark of its own.
A property name or a binding property name that is already in the table is refused with `InvalidOperationException`.
The check runs while the edit model's type is initialized, so the exception surfaces wrapped in `TypeInitializationException` on the first use of the type.

A view-only item takes part in what concerns the screen:

- the required check of `Validate()`
- `RevertInput()`, which writes the confirmed value back to the input and clears its input errors
- the row edit (`BeginEdit` / `CancelEdit`)
- the duplicate-value errors, which land on its binding property like those of a column

It takes no part in what concerns the stored row.
Editing it does not mark the row `Updated`, the reference check does not build its entity from it, and the read-back after a save does not touch it.
The mapper never writes it either: a load and a save read-back keep its value, its input string and its errors.
Loading another row into the same edit model therefore leaves a view-only item as it was.
Call `RevertInput()` to put its input back to the confirmed value, and set the property in your own code to clear the value itself.

### One-line binding setters

The setter of a binding string can be one line, for a view-only item or a handwritten edit model.
Each helper accepts the input, converts it, writes the confirmed value, and clears or registers the conversion error.
The value, the error slots and the messages are those of a generated setter of the same conversion.

| Helper | Converts the input to |
|---|---|
| `SetTextInput(ref field, value)` | A string (empty becomes null) |
| `SetParsedInput<TValue>(ref field, value)` | A value parsed with the type's own `TryParse` and the current culture |
| `SetBinaryInput(ref field, value)` | Bytes decoded from Base64 |
| `SetValueObjectInput<TVo>(ref field, value)` | A string-valued value object |
| `SetParsedValueObjectInput<TVo, TValue>(ref field, value)` | A value object over a parsable type |
| `SetBinaryValueObjectInput<TVo>(ref field, value)` | A binary value object |

The value-object helpers are generated when value objects are, and always in package-reference mode.
The binding property name defaults to the calling member, so call the helper from the setter itself.
A name that is not a binding property name in the column table throws `InvalidOperationException` before the input is stored, because there is no confirmed value to write.
Add the item to the table first, a view-only item through `CollectViewOnlyColumns`.

An input that cannot be parsed keeps the confirmed value and registers the `EditModelMessages.ParseFailed` message.
Its type name is the C# keyword for a built-in type (`int`), the type name for a type of the System namespace (`DateTime`), `byte[]` for Base64, and the full name otherwise.
A value the value object rejects registers its joined validation errors.

### Rules shared by the entity and the edit model: `I{Name}Columns`

When edit models are generated, each table gets a read-only interface named after its entity: `CustomerEntity` gives `ICustomerColumns`.
Both the entity and its edit model implement it, so a rule written once against the columns serves the screen and the stored row alike.

```csharp
// Next to the generated entity, in the same namespace
public partial interface ICustomerColumns
{
    string Label => $"{CustomerId}:{Name}";
}

static string Describe(ICustomerColumns row) => $"{row.Label} ({row.IsActive})";

// The same rule for the stored row and for the screen
Describe(entity);
Describe(mapper.CreateEditModel(entity));
```

A member has the edit model's confirmed-value type, which is nullable even for a NOT NULL column, since a new row has no value yet.
The entity implements a member explicitly when its own property has a different type, which happens for a NOT NULL value-type column.
That member is not public and carries no `[Column]`, so EF Core, the JSON of remote services, and C# reverse engineering do not see it.

The interface lists the columns the edit model has.
It has no navigations and no view-only items, and it leaves out the array and `inet` columns the edit model leaves out.
It is declared `public partial`, so a partial of your own can add members with a default implementation, which are reached through the interface.
It lives with the entity, in the domain layer under `--layered-output`.

A column whose property name equals the interface name stops generation, since a member cannot have the name of its enclosing type.

## Graph save (save parent and children in one call)

```csharp
var order = new OrderEntity { OrderId = 1000, CustomerId = 1 };
order.OrderLines.Add(new OrderLineEntity { OrderLineId = 5000, OrderId = 1000, ProductId = 100, Quantity = 2 });

order.MarkAdded(includeChildren: true);         // Marks the whole aggregate: the same cascade the save follows

var result = await orders.SaveAsync(order);     // Runs INSERT / UPDATE / DELETE per RowState in one transaction
```

`SaveAsync` returns a `SaveResult`: `Count` is the number of rows the save wrote, `Skipped` lists the operations a save hook skipped (see [Before and skip semantics](#before-and-skip-semantics)), and `Deleted` lists the entities the save deleted.
A row the database deleted on its own, through a foreign key's `ON DELETE` or a trigger, is not in `Deleted`.
A deletion that found no row is not counted in `Count`, but its entity is in `Deleted`.
A row that another deletion of the same save took along through a foreign key's `ON DELETE CASCADE` counts in `Count` as a deleted row.
The QuickER Repository, however, does not count the following rows on SQLite and on SQL Server tables without a row version column, so `Count` is lower by their number: a row a trigger deleted first, a row that went through a cascade over a row the save does not hold, and some rows of a table whose primary key is also a foreign key.
The rows are deleted correctly in every case.
The optional second argument is a `SaveOptions`, whose properties decide how the save cascades and how it handles a missing row, a concurrent modification and a skipped operation: `CascadeSave` and `CascadeDelete` (both `true` by default), `InsertWhenUpdateMissing`, `Mode` and `RequireAllOperations`.
Passing `null` uses `SaveOptions.Default`, and an instance is immutable once built, so one instance can serve every save.

```csharp
var keepChildren = new SaveOptions { CascadeDelete = false };
await orders.SaveAsync(order, keepChildren);
```

`MarkAdded(includeChildren: true)` walks the cascade navigations a graph save follows, all the way down.
A freshly built aggregate is therefore marked in one call instead of one call per node; build the graph first, then mark it.

Only `MarkAdded` offers the cascading form.
Marking a whole graph for update would rewrite every row including the untouched ones, and marking a whole graph for removal is what the graph save's `SaveOptions.CascadeDelete` already does from the root alone.

**A child the save deleted leaves its parent's collection.**
After a successful save, a child marked `Removed` is taken out of the collection of a parent the save kept, and stays `Removed` itself, so a reference you held to it can still tell it was deleted.
When an After hook takes the mark off a child the save deleted, the child leaves the collection all the same, and keeps the state the hook gave it.
Only a child the hook marks as a new row (`MarkAdded()`) stays in the collection, and the next save inserts it again.
Left in the collection, it would be deleted again by the next save of the same graph.
A kept parent that holds a deleted child in a collection that cannot remove items, such as an array or a `ReadOnlyCollection<T>`, is refused with a `SaveRefusedException` before anything is written; hold such children in a `List<T>`.
Over the remote services there is one exception: when a server-side save hook marks such a child for deletion, the save succeeds and the child stays in your collection, still `Removed` (the server always receives the children in a list).
The next save of the same graph is refused before it is sent, so read the graph again first.
A child a save hook skipped was not deleted, so it stays in the collection.
A single cascade child has no collection to leave, so it stays on its navigation, still `Removed`; assign null to it once the save is confirmed.
The descendants of a deleted root are left as they are, since the whole subtree went with it.
Every backend behaves the same way, and so does an edit model when the mapper's `AcceptSaved` accepts the save (see [Removing rows](#removing-rows-remove-versus-markremoved)).

**The navigations and the foreign keys must agree.**
Before it writes anything or runs a save hook, a graph save checks the rows it saves: the roots, their cascade children, and every row below a deleted row when `CascadeDelete` is on.
A child held in a parent's collection or single cascade child, and a child whose parent reference points at a row of the save, must carry that parent's key in its foreign key.
A disagreement is refused with a `SaveRefusedException` that names the row, the navigation and both values, whatever the row's state, an unchanged row included, and nothing is written.
The text foreign key of a stored row may differ from the parent's key in case and in trailing spaces: the database accepted that row because its collation sees the two as equal, and the foreign key keeps its own spelling.
A database that tells the two apart is not refused either, so a child of the parent `abc` that is moved to the collection of the parent `ABC` without changing its foreign key stays with its old parent.
The foreign key of a new row must be spelled as the parent's key is.
For example, a save that holds two managers is refused when an employee was moved to the second manager's collection but its `Manager` still points at the first; point `Manager` at the new manager, or set it to null.
This is the same for a self-referencing table and for a parent in another table.
A deleted child is not checked.
A new child (`Added`) whose foreign key is unset (null, zero, an empty string, or a value object holding one of them) takes its parent's key instead.
The key is filled just before the child's Before hook, after the parent's, so a key a parent's hook assigns reaches the child.
When the save fails, the foreign keys it filled go back to unset, except those a hook or your code has set to another value since.
A child held by two parents with its foreign key unset is refused, since the save cannot tell which one it belongs to.

**A row changed through two instances is refused.**
A graph can hold the same row twice, for example when two Includes each load it.
When two of those instances carry changes that would write the row twice, the save is refused with a `SaveRefusedException`.
Deleting one instance and adding another with the same key is a replacement and goes on.
A new row below a deleted row is not written, so it does not count as a change.
When only one instance carries changes, the save writes that one, and EF Core leaves the unchanged instances untracked.

**One instance with changes reached through two paths is refused.**
The same instance can sit in two collections of the save, or be passed twice in the list of a save of many roots.
When that instance carries changes of its own (new, updated or deleted), the save is refused with a `SaveRefusedException` that names the row, since it would write the row once per path.
Linking the rows of one `GetAllAsync` by their foreign keys can give this shape, and so can a tracking query of your own `DbContext` (the `Include` of a generated repository returns a separate instance per place).
Take the row out of one of the collections before you save it.
An instance without changes reached twice goes on, unless a row below it carries changes: each path walks below the instance again and would write that row once per path, so the save is refused the same way.
When both paths delete the instance (it sits, for example, in a collection of a deleted parent twice), the save is refused as well, since it would write the deletion twice.

**A row of a self-referencing table can sit below itself.**
Linking the rows of one `GetAllAsync` by their foreign keys puts a row below itself when its parent is the row itself, or a row below it.
A graph save and `MarkAdded(includeChildren: true)` do not go back to a row they are below, so such a graph is saved like any other as long as the row and the rows below it have no changes.
When one of them does, the save reaches it through two paths and is refused as above; take the row out of the collection below it before you save it, or save the row alone with `CascadeSave = false`.

Every backend runs these checks; a remote client runs them before it sends the graph.

### The flow of a save and the order of the writes

A save checks the graph, calls every Before hook, checks the graph again, and then writes the rows in one transaction.

<!-- flow-diagram: graph-save-flow -->

```mermaid
flowchart TD
  check["Check the graph"]
  before_write["Before hooks: new and updated rows (parents first)"]
  before_delete["Before hooks: deleted rows (children first)"]
  check_again["Check the graph the hooks changed"]
  subgraph tx["One transaction"]
    order["Decide the order of the writes"]
    write["Write the rows"]
    after["After hooks: together, in the order of the writes"]
    rewrite["Write the columns After changed once more"]
    commit["Commit"]
  end
  local["Update your entities (state, row version, deleted children leave their collections)"]
  undone["On a failure at any point, undo everything (the rows keep the state they had before the save)"]
  check --> before_write --> before_delete --> check_again --> tx --> local
  order --> write --> after --> rewrite --> commit
  tx -.-> undone
```

Every backend calls the After hooks once all the rows are written.

**The save decides the order of the writes.**
You do not have to care about the order you pass the rows in.
The save keeps three rules:

1. A new row, or a row whose alternate key (a unique column that a foreign key references) changes, is written before the rows that name the new value.
2. A row that gives up a primary key or a unique value is written before the row that takes it.
3. A row is deleted, or its alternate key changed, after the rows that stop naming the old value.

A save that cannot keep all three is refused if the database does not accept it, and nothing is written.
Swapping the unique values of two rows is one example; split it into two saves.
The in-memory repository accepts that swap.

To decide the order, every backend reads the stored row of only those rows whose values another row of the save gives up, takes or names.
A save of one row, and a save that only adds rows, reads nothing.
The values of a deleted row are the stored ones, so a row you changed before marking it as deleted still counts with the value the database holds.
Text is compared without regard to case and trailing spaces.

The order of the writes cannot help in these cases:

- A unique value that contains a null is not treated as handed over.
  A unique constraint of SQL Server allows a single NULL, so a new row that takes the NULL of a row the same save deletes can be refused there.
- The save does not see that the database deletes an unchanged row through `ON DELETE CASCADE`.
  A row that takes the unique value of such a row can be written before the deletion and refused.
  A row that stops naming such a row can be written after the deletion and refused.
  Mark the row that goes away as deleted as well.
- The EF Core repositories write a changed alternate key before every other statement.
  When a save changes an alternate key and points the rows that name its old value at another row, the foreign key refuses it.
  Point the rows elsewhere in one save and change the value in the next.
  A deleted row whose alternate key was changed in memory can also be refused when the same save writes a row that stops naming it or takes its stored value.
  Leave the alternate key of a row you delete as it is.
- When a save has more than one reason to be refused, the backends may report different failures.
  Either way the save writes nothing.

**One shape cannot be saved in a single call.**
It deletes a row, adds a new row that takes its unique value, and points the rows that named the deleted row at the new one, such as moving the children of a parent under its replacement.
With a `NO ACTION` foreign key, writing the new row first is refused by the unique constraint, and deleting the old row first is refused by the foreign key of the rows that still name it.
Split it into three saves around a temporary value: add the new row with a temporary value and point the rows at it, then delete the old row, then give the new row its value.
The in-memory repository accepts the single save, as it does not check foreign keys (see [In-memory repositories for tests](code-generation-backends.md#in-memory-repositories-for-tests-generateinmemoryrepositories)).

### Saves inside a TransactionScope

When you show rows on a screen after the scope rolled back, read them again.
What happens when you keep using the same rows without reading them again depends on the implementation target.

| Repository | When the scope rolls back |
|---|---|
| QuickER Repository (SQL Server) | The save is undone, and your rows return to what they were before the save |
| QuickER Repository (SQLite), in-memory, remote | They take no part in the scope, so the save stays, and your rows stay as the save left them |
| EF Core Repository (SQL Server) | The save is undone, but your rows stay as the save left them. Read the rows again |

The EF Core Repository refuses some saves inside a scope.
On SQLite, every read and write fails with an `InvalidOperationException`.
On SQL Server, a save with hooks and a save that mixes updates and deletes fail with an `InvalidOperationException`.

A [two-way sync](code-generation-sync.md) inside a scope is refused at its start with an `InvalidOperationException`.

**The rows of the QuickER Repository (SQL Server) return as follows.**

- An added row returns to `Added`, an updated row to `Updated`, and a deleted row to `Removed`.
  The next save writes the same changes again.
- The row version and the foreign keys the save filled in return to their values before the save.
- A child that was deleted and taken out of its collection returns to its place.
- The values you changed and the removals you marked after the save stay.
- A row the save deleted that you marked with `MarkAdded()` becomes `Updated`, because the database still holds it.
  If you changed its primary key before marking it, it is another, new row and stays `Added`.

The rows return after the scope has ended, when you read `RowState` (or `IsAdded` and the like) or save the row again.
`ToJson()`, `Clone()` and building an EditModel bring them back too.
A deleted child returns to its collection when you save, call `ToJson()` or `Clone()`, or build an EditModel, not when you read `RowState`.

The following values therefore still look as they did before the rollback.

- A row version you read before `RowState`.
  Saving the row itself puts the right version back first.
  If you hand the value you read to another entity or another process that writes with it, the write is a conflict because the version is stale (a direct `UpdateAsync` returns `false` when the row is gone).
  It never silently overwrites someone else's change.
- A child collection you read before a save, `ToJson()` and the like.
  The deleted children are missing from it.
- A list of children you took into a variable before the rollback.
- A foreign key the save filled in, when you read it before `RowState`.
- Values you copied before the rollback, such as a DTO, the result of `Clone()`, a `SaveResult`, or an EditModel that went through `AcceptSaved`.

When a scope times out, the rows can return while the code inside it is still running.

A save of the QuickER Repository (SQL Server) runs at `READ COMMITTED` whatever the isolation level of the scope, and the reads and writes after it in the same scope run at `READ COMMITTED` too.

**Call `AcceptSaved` after the scope has committed.**
If you call it earlier, the EditModel stays as saved after a rollback, and the next save does not send its edits.

```csharp
var order = mapper.CreateEntity(editModel, includeRemoved: true)!;

using (var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
{
    await orders.SaveAsync(order);
    await stocks.SaveAsync(stock);
    scope.Complete();
}

// The scope has committed, so the rows on the screen can be marked as saved
mapper.AcceptSaved(editModel, order);
```

### Which saves go through and which are refused

A save is refused at one of three points, and it leaves nothing behind at any of them.

- Before the hooks: the graph alone shows that it cannot be saved
- After every Before hook was called: the graph the hooks changed cannot be saved
- Once it has started to write: the database refuses a row, a row is missing or has another version, or an After hook changes a primary key or throws

A green border and ✓ mark what goes through, a red border and ✕ what is refused, and a yellow border and → what waits for the next save.

Refused before the hooks:

<!-- flow-diagram: graph-save-before-hooks -->

```mermaid
flowchart LR
  start["Call the save"]
  twice["✕ One instance with changes is in two places of the graph"]
  two_changed["✕ Two instances of one row have changes"]
  two_parents["✕ Two parents hold a new child whose foreign key is unset"]
  mismatch["✕ The foreign key of a child differs from the key of the parent that holds it"]
  fixed_list["✕ A kept parent holds a deleted child in a collection that cannot remove items, such as an array"]
  asked["✓ Call the Before hooks"]
  nothing["Nothing is written and no hook is called"]
  start -- "none of these" --> asked
  start --> twice --> nothing
  start --> two_changed --> nothing
  start --> two_parents --> nothing
  start --> mismatch --> nothing
  start --> fixed_list --> nothing
  classDef saved stroke:#2da44e,stroke-width:3px
  classDef refused stroke:#cf222e,stroke-width:3px
  class asked saved
  class twice,two_changed,two_parents,mismatch,fixed_list refused
```

Refused after the Before hooks:

<!-- flow-diagram: graph-save-after-hooks -->

```mermaid
flowchart LR
  before["Call every Before hook"]
  unmarked["✕ A hook took the mark off a new or updated row that had not been asked yet"]
  rekeyed["✕ A hook changed the primary key of a stored row"]
  both["✕ With the marks of the hooks, one row would be both updated and deleted"]
  fixed_list_after["✕ A hook marked a child as deleted in a collection that cannot remove items"]
  names_deleted["✕ A new row, or a row whose foreign key changed, names a row the same save deletes"]
  nothing_written["Nothing is written"]
  write["Write all the rows, then call the After hooks"]
  changed_in_after["✕ An After hook changed a primary key or the value of an excluded unbounded binary column"]
  failed["✕ The database refuses a row, a row is missing or has another version, or an After hook throws"]
  undone["Everything written is undone"]
  saved["✓ Saved"]
  later["→ Waits for the next save"]
  before -- "none of these" --> write
  before --> unmarked --> nothing_written
  before --> rekeyed --> nothing_written
  before --> both --> nothing_written
  before --> fixed_list_after --> nothing_written
  before --> names_deleted --> nothing_written
  write --> saved
  write --> changed_in_after --> undone
  write --> failed --> undone
  saved -- "a mark made after the save has passed the row" --> later
  classDef saved stroke:#2da44e,stroke-width:3px
  classDef refused stroke:#cf222e,stroke-width:3px
  classDef later stroke:#bf8700,stroke-width:3px
  class saved saved
  class unmarked,rekeyed,both,fixed_list_after,names_deleted,changed_in_after,failed refused
  class later later
```

When the database refuses a row, the exception is the one of the database provider (with EF Core, a `DbUpdateException`, or an `InvalidOperationException` that reports a circular dependency between the writes).
A missing row or another version is a `SaveConflictException`.
Every other refusal is a `SaveRefusedException`, which derives from `InvalidOperationException`, and nothing was saved.
Its message names the row and the remedy, and its `Rows` lists the rows the message shows.

**A save is refused when a row starts to name a row the same save deletes.**
This applies to a new row and to a row whose foreign key the save changes.
Such a row would be deleted along with the other one, lose the reference, or be refused by the database.
When the same save adds a row with the key of the deleted one, the reference names that new row and goes through.
A row that named the deleted row before the save is left to the `ON DELETE` of the foreign key.
A logical foreign key does not count, since the database does not check it.
A reference that differs from the key of the deleted row only in case or trailing spaces is not noticed, and the collation of the database decides.
Spell a foreign key the way the parent's key is spelled.

**A save is refused when it would both update and delete one row.**
The exception is a mark made after the save has passed the row, which waits for the next save.

Some examples follow. An order and its lines are a parent and its children, and an order has a unique slip number and a foreign key that names its original order.

<!-- save-table: examples -->

| What you do | Result | What to do instead |
|---|---|---|
| Delete order A and add a new order with the same primary key | ✓ | |
| Delete order A and move its line to order B | ✓ | |
| Delete order A and add a new order that names A as its original order | ✕ Before writing | Name an order that stays, or do not delete A |
| Delete order A and add a new order with the same primary key and a new line | ✓ | |
| Delete order A and attach its stored line to a new order with the same primary key | △ Depends on the foreign key and the backend | Change the values of the loaded order and save it instead of replacing it |
| Swap the slip numbers of two orders | ✕ By the database (in-memory accepts it) | Split it into two saves |
| Give the slip number of the deleted order A to a new order, and have the Before hook of A skip the deletion | ✕ By the database | Give the new order another number when A stays |
| The Before hook of a line takes the mark off an order that has not been asked yet, with `MarkUnchanged()` | ✕ After the Before hooks | Return `Skip` from the Before hook of the row that should not be written |
| The Before hook of a new order takes the order's own mark off with `MarkUnchanged()` | ✓ The order is written | Return `Skip` to leave it out |
| The Before hook of a new order assigns its primary key | ✓ The foreign keys of its lines follow | |
| The Before hook of a stored order changes its primary key | ✕ After the Before hooks | Delete the old order and add a new one |
| Load the same order twice, update one instance and delete the other | ✕ Before the hooks | Make the changes on one instance |
| Update one instance, and have a Before hook mark the other one as deleted | ✕ After the Before hooks | Make the changes on one instance |
| Update one instance, and have an After hook mark the other one as deleted | → The deletion waits for the next save | Save again |

### Quick reference: when additions, updates and deletions overlap

✓ goes through, ✕ is refused, → waits for the next save, and △ depends on a condition.
The words after ✕ tell when the save is refused.

**Two instances of the same row**

The answer is the same whichever you pass first.

<!-- save-table: same-row -->

| One instance \ the other | New | Updated | Deleted | Unchanged |
|---|---|---|---|---|
| **New** | ✕ Before the hooks | ✕ Before the hooks | ✓ Replaces the row | ✕ By the database |
| **Updated** | ✕ Before the hooks | ✕ Before the hooks | ✕ Before the hooks | ✓ Updates it |
| **Deleted** | ✓ Replaces the row | ✕ Before the hooks | ✕ Before the hooks | ✓ Deletes it |
| **Unchanged** | ✕ By the database | ✓ Updates it | ✓ Deletes it | ✓ Writes nothing |

The `Count` of a save that replaces a row is 1 with EF Core only; the other backends count the deletion and the insert, 2.
Where no row with that key is stored, the deletion does nothing and the new row stays.
The EF Core repositories report that deletion as a conflict instead, the no-row delete asymmetry described in [Removing rows](#removing-rows-remove-versus-markremoved).

When one instance has no changes and a Before hook marks it as deleted:

<!-- save-table: same-row-marked-by-hook -->

| When the mark is made \ the other instance | Updated | Unchanged |
|---|---|---|
| **Before the save has passed the row** | ✕ After the Before hooks | ✓ Deletes it |
| **After it has** | → The deletion waits for the next save (the update is written) | → The deletion waits for the next save |

**A parent and a child in its collection**

`CascadeSave` and `CascadeDelete` have their default, `true`.

<!-- save-table: parent-and-child -->

| Parent \ child | New | Updated | Deleted | Unchanged |
|---|---|---|---|---|
| **New** | ✓ Adds both | ✓ Adds the parent and moves the child | ✓ Adds the parent and deletes the child | ✕ Before the hooks |
| **Updated** | ✓ Updates the parent and adds the child | ✓ Updates both | ✓ Updates the parent and deletes the child | ✓ Updates the parent only |
| **Deleted** | ✓ Deletes the parent. **The new child is not written** | ✓ Deletes both | ✓ Deletes both | ✓ Deletes both |
| **Unchanged** | ✓ Adds the child | ✓ Updates the child | ✓ Deletes the child | ✓ Writes nothing |

A new child below a deleted parent is left unwritten without an exception.
Its Before hooks run as a deletion, and the child stays `Added`.
Move a child you want to keep to a parent that stays before you save.

An unchanged child below a new parent still names its old parent in the database, so the save refuses it.
To move the child, set its foreign key to the key of the new parent and mark it with `MarkUpdated()`.
If you only change the foreign key and leave the mark out, the save goes through, adds the parent alone, and the child stays with its old parent.

**A row that names a deleted row from outside it**

<!-- save-table: deleted-row-named -->

| The row that names it | A new row | A row whose foreign key this save changes | A row that named it before |
|---|---|---|---|
| **Answer** | ✕ Before writing | ✕ Before writing | △ As the `ON DELETE` of the foreign key says |

The in-memory repository has no foreign keys, so a row that named the deleted row before keeps the value.

**Handing over a primary key or a unique value**

The answer is the same whichever you pass first.

<!-- save-table: handover -->

| The row that holds the value \ the row that takes it | New | Updated |
|---|---|---|
| **Deleted** | ✓ Takes the value | ✓ Takes the value |
| **Updated** | ✓ Takes the value | ✓ Takes the value |
| **Keeps it** | ✕ By the database | ✕ By the database |

The primary key of a stored row cannot change, so a primary key passes only from a deleted row to a new one.

When an EF Core repository replaces a row (deletes it and adds one with the same primary key), the replaced row can keep old values from the database, and a changed child attached to the new row can be deleted without an error.
With EF Core, change the values of the loaded row and save it instead of replacing it.
How EF Core orders its statements is described in [EF Core mode](code-generation-backends.md#ef-core-mode-generateefcorerepositories).

### Children the graph save does not follow

A relationship can be excluded from graph save with "Exclude from graph save (load with Include only)" in its properties panel (see [ER diagram editing](er-editor.md#relationships)).
The child navigation is still generated and `Include` still loads it, but its attribute carries `cascade: false`, so nothing that walks the cascade follows it.

- `SaveAsync` does not write the rows below it: a child marked `Added`, `Updated` or `Removed` there is neither inserted, updated nor deleted, nor counted in the result.
  The child keeps its `RowState`, since the save did not write it: `AcceptChanges`, the mapper's `AcceptSaved` and the removal of deleted children leave it as it is.
  Save such children through their own repository.
- `IncludeGraph()` does not load them, and `MarkAdded(includeChildren: true)` does not mark them.
- Neither `SaveOptions.CascadeDelete` in a graph save nor `cascadeDelete` in `ExecuteDeleteAsync` deletes them.
  When the parent row is deleted or its key changes, the database's own referential action decides what happens to them: `NO ACTION` refuses the delete and the save rolls back, `CASCADE` deletes them, and `SET NULL` / `SET DEFAULT` clear their foreign key.
  A foreign key with `ON DELETE CASCADE` therefore still deletes them in the database.
  A logical foreign key has no action in the database, so the child rows stay and keep the old value.
- Before deleting such a parent, call `CheckReferencesAsync`: it counts this foreign key and logical foreign keys too (see [Reference pre-check](#reference-pre-check-checkreferencesasync)).

The flag works only on a relationship that generates navigations.
A many-to-many relationship generates none, so the flag has no effect there, and generation reports nothing.

Edit models do not get the excluded navigation, for two reasons.
An edit model mirrors one save unit of a screen, so a child the save never writes must not look editable there.
A read-only copy would add generated code that still looks like an editable edit model, and the mapper's change tracking and `AcceptSaved` would have to treat it as a third kind of navigation.
Read such children through the entity's navigation after an `Include`.

For the same reason, the parent of an excluded relationship never becomes the child edit model's `ParentModel`.
The typed `ParentModel` of a concrete edit model counts only the parents that own the row in graph save.
A line that belongs to one invoice and also references a tax code through an excluded relationship gets a typed `ParentModel` of the invoice's edit model type.
An edit model whose only parent relationship is excluded gets no typed `ParentModel`.

## Save hooks (ISaveHook)

A mechanism that inserts processing before and after each operation of a graph save (`SaveAsync`).
The main use cases are a single-row skip based on a state check in the before-step, and registering file data within the same transaction in the after-step, which makes the save and the blob write atomic.
Hooks are always generated; if none are registered they are a complete no-op.

Implement `ISaveHook<TEntity>` and register it in DI.
Both methods have a default implementation, so you can write only the one you need.

```csharp
public sealed class DocumentSaveHook : ISaveHook<DocumentEntity>
{
    // Just before the operation. SaveHookDecision.Skip skips this one row (the default proceeds)
    public Task<SaveHookDecision> BeforeSaveAsync(
        DocumentEntity entity, SaveOperation operation, CancellationToken ct = default)
    {
        // Example: only approved documents may be deleted (other deletes are skipped)
        if (operation == SaveOperation.Delete && !entity.IsApproved)
            return Task.FromResult(SaveHookDecision.Skip("The document is not approved."));

        return Task.FromResult(SaveHookDecision.Proceed);
    }

    // Once every row is written, before commit. The context joins the same transaction
    public async Task AfterSaveAsync(
        DocumentEntity entity, SaveOperation operation, ISaveHookContext context,
        CancellationToken ct = default)
    {
        if (operation == SaveOperation.Insert)
        {
            // Stream into the excluded (blob) column, in the same transaction as the save
            await context.WriteBinaryColumnFromFileAsync(
                nameof(DocumentEntity.Payload), entity.DocumentId, "/tmp/upload.bin", ct);
            // Leave an audit row through raw SQL, also in the same transaction
            await context.ExecuteSqlAsync(
                "INSERT INTO audit (note) VALUES (@note)", new { note = $"created {entity.DocumentId}" }, ct);
        }
    }
}
```

```csharp
// DI registration (Singleton or Scoped; use Scoped when the hook consumes scoped services)
services.AddSingleton<ISaveHook<DocumentEntity>, DocumentSaveHook>();

// The entity types can also be derived from the instance itself: this registers the hook for
// every ISaveHook<TEntity> it implements, so one hook can cover several tables without a line each
services.AddSaveHook(new AuditSaveHook());
```

Without a DI container, build a `SaveHookRegistry` and hand it to the repository constructor.
Hooks fire in the order they were added, exactly as with the DI-backed registry.

```csharp
var hooks = new SaveHookRegistry()
    .Add<DocumentEntity>(new DocumentSaveHook())
    .Add<OrderEntity>(new OrderSaveHook());

var documents = new DocumentRepository(connectionFactory, hooks);
```

Building the registry is not thread-safe, so add every hook before handing it to a repository.
Resolution afterwards is read-only.

You can register multiple hooks for the same entity type.
Before runs in registration order and short-circuits the moment one returns `SaveHookDecision.Skip`: the remaining Before hooks are not called, and that row is skipped.
After also runs in registration order.
A hook registered for the base type (`ISaveHook<EntityBase>`) is called for the rows of every table.
The hooks of the table come first and those of the base type after them; when a hook of the table skips the operation, the hooks of the base type are not called.
An exception thrown by Before or After propagates as-is and rolls back the entire save.
A target with a real transaction rolls the transaction back, and in-memory never published the writes in the first place (see below).

**Only `SaveAsync` is targeted**, in both the single and the multiple form.
Direct calls to the low-level APIs `InsertAsync` / `UpdateAsync` / `DeleteAsync`, and `BulkInsertAsync`, bypass the hooks and do not fire them.

### Before and skip semantics

Before runs for every row of the save before the save writes its first row.
`SaveHookDecision.Skip` skips only that entity's single operation; other rows proceed.
The save reports each skipped operation in `SaveResult.Skipped`, in the order the hooks were called, as a `SkippedOperation`: the entity, its key, the operation, the reason passed to `Skip` (unchanged, or `null` when none was given), and the type name of the hook that declined.
A remote repository does not carry the hook's type name, so `HookTypeName` is `null` there.
When a hook skips a row that another server-side hook added, the client holds no such row, so the operation is not in `Skipped` and `SaveResult.UnsentSkippedCount` only counts it (on a direct connection the added row is in `Skipped` as well, and the count is 0).
The save succeeded, so there is nothing to send again.
There is no conversion from `bool`, so a hook written for an earlier version stops compiling instead of skipping every row.
A skipped row does not get an After call, and its `RowState` is left unchanged.
A value Before wrote to the entity stays on it when the row is skipped, and when it is deleted, on every backend and over the remote services alike.
The mapper's `AcceptSaved` therefore keeps the edit model of a skipped insert or update as it was, and the next save tries it again (see [Edit model save workflow](#edit-model-save-workflow)).
A skipped deletion of a child in a collection also stays pending, because the child stays in its parent's collection.
A skipped deletion of a single cascade child leaves the edit model `Removed` too, and the next save tries it again.
A skipped deletion of a root stays pending in the same way.

Because a skip is isolated, consistency is the hook author's responsibility.
In particular, deletes run children-first, so **skipping only the root of a subtree delete leaves the children deleted and the root behind**.
Every backend runs the delete hooks of a deleted entity's descendants children first, and runs them for an `Added` descendant too, although it has no row to delete.
Three things about the order of the hooks are promised.
The Before hooks of new and updated rows run parents first.
The Before hooks of deleted rows run children first.
The Before hooks of deleted rows run after those of the new and updated rows.
The After hooks run once the save has written every row, in the order the rows were written.
To stop the parent, the children's hooks must also skip.
An inconsistent skip, such as skipping a new parent while saving a new child, falls to the safe side through an FK constraint violation, an exception, and a full rollback, provided the FK constraint is actually defined in the database.

### Requiring every operation (RequireAllOperations)

When a save must either do everything or nothing, set `SaveOptions.RequireAllOperations`.
The first operation a Before hook skips then stops the whole save with a `SaveOperationRejectedException` instead of being left out, and the exception's `Rejected` names that operation as a `SkippedOperation`.

```csharp
try
{
    await documents.SaveAsync(documentsToSave, new SaveOptions { RequireAllOperations = true });
}
catch (SaveOperationRejectedException ex)
{
    // Nothing was saved; ex.Rejected.Entity, .Operation and .Reason say which row the hook declined and why
}
```

Nothing the save wrote is kept: the repository rolls its transaction back, and in-memory never publishes the writes.
The entities keep their `RowState`, so the same graph can be saved again once the cause has been dealt with.
Unlike a `SaveConflictException`, reading the rows again does not change the outcome.
The Before hooks called ahead of the declining one have run, but no row has been written yet and no After hook has run.
What those Before hooks did outside the database is not undone, and the values they assigned to an entity stay on it.

The same option also turns a deletion that finds no row into a failure.
By default the QuickER Repository and in-memory treat deleting a row another writer already deleted as done, while EF Core reports it (see the known limitations of [Optimistic concurrency (rowversion)](code-generation-columns.md#optimistic-concurrency-rowversion)).
With `RequireAllOperations`, every backend reports it as a `SaveConflictException` with `Reason` `NotFound`, for a deleted root and for a cascade child alike.
The `Added` descendants of a deleted row have no row to delete and are never written, so they do not count.
The QuickER Repository looks for the rows before it writes the first one, so a row that a database trigger deletes during an earlier deletion of the same save is not a failure.
EF Core reports such a row as a `SaveConflictException`, with or without `RequireAllOperations`.

Over a remote repository the server answers with HTTP 422, and the client throws the same exception naming its own entity (see [How errors are classified](code-generation-remote.md#how-errors-are-classified)).
When the declined row is one that another server-side hook added, the client holds no such row, so `Rejected` is `null`.
`EntityTypeName`, `Operation` and `Reason` on the exception then say what was declined.

**Only some exceptions say for certain that the save was rolled back.**

| Exception | What the save left behind |
|---|---|
| `SaveOperationRejectedException` | Nothing: the save was rolled back |
| `SaveRefusedException` | Nothing: the save was refused before it wrote, or rolled back |
| `SaveConflictException` | Nothing: the save was rolled back |
| `RemoteRepositoryException` with `StatusCode` 400 | Nothing: the server refused the request before it saved |
| `WriteOutcomeUnknownException` | Unknown: the save was sent and its answer was lost |
| Any other exception, such as a 500, a timeout, a cancellation or a dropped connection | Unknown: the save may have committed before the failure reached the caller |

After an exception of the last two kinds, read the rows again before deciding to save them again (see [Unreachable servers and writes of unknown outcome](code-generation-remote.md#unreachable-servers-and-writes-of-unknown-outcome)).

### After and the context

After receives an `ISaveHookContext` that joins the in-flight transaction, once the save has written every row and before commit.
On every backend, all the rows of the save are written by the time the first After runs.
Calling the repository's ordinary APIs from within the hook would contend for locks on a separate connection, so use the operations exposed through `context`.
Because throwing from After rolls back the whole save, the half-finished state of "the row exists but the file is not registered" is structurally impossible.
In-memory gives the same guarantee by staging its writes and publishing them only once every phase has succeeded.

The context provides two operations and does not expose raw handles.

- `WriteBinaryColumnAsync(propertyName, key, stream, length?)`, and the file convenience method `WriteBinaryColumnFromFileAsync(propertyName, key, path)`.
  Both stream-write to an excluded column (when `ExcludeUnboundedBinaryColumns` is enabled); name the column with `nameof`.
  A property that is not an excluded column, a computed column, or no column at all is refused with `ArgumentException`, and nothing is written.
- `ExecuteSqlAsync(sql, parameters)` for arbitrary DML, such as an audit row or a write to a related table.

A write that fails leaves the column as it was, even when the hook catches the exception and the save goes on to commit.
On SQLite the write runs inside a savepoint and rolls back to it; on SQL Server it is a single statement.

To change a value of a row the save writes, set the entity's property rather than writing the row with SQL in After (see [Changing row values in a hook](#changing-row-values-in-a-hook)).
SQL in After suits writes to other tables, such as an audit row; a saved row it writes has to be read again before its next save (see [Optimistic concurrency (rowversion)](code-generation-columns.md#optimistic-concurrency-rowversion)).

**After cannot make room for a row of the same save, or add a row it needs.**
After runs once the rows are written, so the database refuses the save before After is called.
Hand such a row to the save, or do the work in Before.

| What After does | What to do instead |
|---|---|
| Deletes, with SQL, a row that holds the primary key or a unique value of a new row | Mark that row with `MarkRemoved()` and hand it to the same save |
| Deletes, with SQL, a row that references a deleted row | Mark that row with `MarkRemoved()` and hand it to the same save |
| Adds, with SQL, the parent a written row references | Mark the parent with `MarkAdded()` and hand it to the same save |
| Adds, with SQL, a row the save updates | Mark that row with `MarkAdded()`, or enable `InsertWhenUpdateMissing` |
| Adds, with SQL, a row that references a deleted row (an audit record, for example) | Record the value of the key without a foreign key to the deleted row |
| Changes a value of another row, meaning it to be written | Change it in Before |

A row added in Before to a cascade collection of the row the hook was given is written by the same save as well.
The EF Core version does not save a child that Before adds to a new parent, though, so add it before you hand the graph to the save.

**The SQL of After sees the rows as the save left them.**
Take particular care with the following: nothing refuses them, and only the result differs.

| What the SQL of After does | Result | What to do instead |
|---|---|---|
| Deletes a row the save writes | The save succeeds, and the row is gone | Leave the row out of the save, or return `Skip` from Before |
| Changes a column of a row the save writes | The value of the SQL stays. On a table with a version, the version you hold is then behind, and the next save reports a conflict | Change the value on the entity in Before |
| Counts or aggregates rows | The number reflects every row the save wrote and deleted | Count before the save when you need the earlier number |
| Copies an updated row to a history table | The new values are copied | Read the former values in Before, as in the example below |
| Copies a deleted row to an archive table | Zero rows are copied, and nothing is kept | Read the former values in Before, as in the example below |

Keep a history or an archive in the hook of the row itself.
The row has already changed or gone by the time After runs, so read the former values in Before and keep them.
The entity of a deleted row still holds values, but they differ from the stored ones when you edited it before deleting it.

```csharp
// Takes a repository and keeps values, so register it as Scoped
public sealed class DocumentHistoryHook(IDocumentRepository documents) : ISaveHook<DocumentEntity>
{
    private readonly Dictionary<DocumentEntity, string> _titles = new(ReferenceEqualityComparer.Instance);

    public async Task<SaveHookDecision> BeforeSaveAsync(
        DocumentEntity entity, SaveOperation operation, CancellationToken ct = default)
    {
        // Drop what a refused save left behind
        _titles.Remove(entity);

        // Read the stored values before the update or the delete, while they are still there
        if (operation != SaveOperation.Insert
            && await documents.GetByIdAsync(entity.DocumentId, ct) is { } stored)
            _titles[entity] = stored.Title;

        return SaveHookDecision.Proceed;
    }

    public async Task AfterSaveAsync(
        DocumentEntity entity, SaveOperation operation, ISaveHookContext context,
        CancellationToken ct = default)
    {
        if (_titles.Remove(entity, out var title))
            await context.ExecuteSqlAsync(
                "INSERT INTO document_history (document_id, title) VALUES (@id, @title)",
                new { id = entity.DocumentId, title }, ct);
    }
}
```

What Before reads is what the database holds.
Reading through the repository of the same scope does not mix in the new values you set on the entity being saved.
A refused save may never call After, so drop the kept value at the start of Before.
Otherwise, saving the same entity again as a new row writes the value of the refused save to the history.

Write what you kept in After.
What After writes through `context` is rolled back together with a save that fails.
Before runs outside the transaction of the save, so what it writes to the database stays even when the save is refused.

`operation` receives the operation that actually happened.
If `InsertWhenUpdateMissing` is set and no update target is found so it switches to INSERT, Before is called once with `Update` and After is called with the actual `Insert`.

### Changing row values in a hook

A hook can change the values of any row of the graph, not only the row it was given.

**The same save writes what Before changes.**
When you change a row that had no changes, mark it with `MarkUpdated()`, as code outside a hook does.
The save then calls that row's own Before hooks and writes the row.
A value set on a row without the mark is not saved.
The same holds for a row below a root without changes: the save writes it as its mark says.
A mark that does not fit the stored row, such as `Added` on a row that exists, is refused by the database.

Rewriting the mark of a row that has been asked does not change the operation Before was given, and the save writes the row.
Return `SaveHookDecision.Skip` to stop an operation.
A removal marked on a row whose Before hooks have run is left for the next save.
Taking the mark off a new or updated row that has not been asked yet would lose its changes, so the save is refused with a `SaveRefusedException`.
The removal mark of a row that has not been asked yet can be taken off.
The row then stays, so a row of the same save that takes its primary key or a unique value is refused by the database.

**Before can assign the primary key of a new row.**
The foreign keys the save fills in on its children follow, even when a later hook assigns the key.
A foreign key your own code set is not rewritten.
The primary key of a stored row cannot change, whether the save updates, deletes or skips the row.
If it is changed, the save is refused with a `SaveRefusedException`.
A save that is refused or fails puts the primary keys the hooks changed back.

Under a retrying execution strategy of EF Core, Before runs once per attempt.
Before it tries again, the save puts the primary keys, the marks and the collections of the graph back to what you passed in.
The state a hook keeps itself is not put back, so a hook that counts its calls counts every attempt.

**When After changes a value of a row the save writes, the save writes the changed columns once more before the commit.**
That write does not call the hooks again and does not count in `SaveResult.Count`.
It is one more `UPDATE`, so a database trigger runs once more for that row.
A save whose After hooks change no value runs no extra statement.
Setting the value in Before, where you can, needs only one write.

Keep these points in mind when you change a value in After.

- The primary key cannot be changed, neither of a row the save wrote nor of one it deleted.
  If it is, the save fails with a `SaveRefusedException` and rolls back.
- If SQL from the hook deleted the written row, the save fails with a `SaveConflictException` whose `Reason` is `NotFound`, and rolls back.
  Neither `ForceOverwrite` nor `InsertWhenUpdateMissing` inserts the row again.
- A value set on a row the save does not write is not written by that save.
  Mark the row with `MarkUpdated()`, and the next save writes it.
- An excluded unbounded binary column is not among the columns written once more.
  When After assigns another value to that column of a row the save wrote, the value would be lost, so the save fails with a `SaveRefusedException` and rolls back.
  Write it with `WriteBinaryColumnAsync` in After, or assign the value of a new row in Before.
  You can assign the value to the entity as well once `WriteBinaryColumnAsync` has written it.
  You can also let go of the value (assign `null` or an empty array), and the stored value stays.
  The EF Core version does not refuse yet, and does not save the assigned value.

### Differences by implementation target

| Target | How hooks run | `WriteBinaryColumnAsync` | `ExecuteSqlAsync` |
|---|---|---|---|
| QuickER Repository (SQL Server / SQLite) | Full support; every Before runs before the first write, and every After runs together once the rows are written, in the order of the writes | Supported | Supported |
| EF Core Repository (`GenerateEfCoreRepositories`) | Supported; every Before runs before `SaveChanges`, and every After runs together after it, in the order of the writes. Under a retrying execution strategy, Before and After run once per attempt. Running `SaveChanges` again after a statement that matched no row does not run them again | Throws `NotSupportedException` | Supported |
| In-memory (`GenerateInMemoryRepositories`) | Supported (pseudo transaction). Every Before runs first, then the writes, then every After, in the order of the writes | Writes to the store | Throws `NotSupportedException` |
| Remote (`--generate-remote-services`) | A hook registered in the server-side DI fires | Follows the server-side real implementation | Follows the server-side real implementation |

The in-memory store has no real transaction, but the save unit is all-or-nothing through copy-on-write: every write is staged and published as one unit only after the last phase succeeds, so nothing a failed save wrote (including a blob written by After) is ever visible, and a concurrent writer's changes cannot be trampled by the failure.

With remote services, a row the server skipped in Before travels back in the save response, so the client-side `RowState` is left untouched as well (the row stays pending and is retried on the next save), exactly as on a direct connection.
The values the server's hooks set on the rows it saved travel back too.
When the server refuses the graph, the client also throws the same `SaveRefusedException` as a direct save, and its `Rows` are the client's own rows.
The message can show a value that a server-side hook assigned.
When the message would show a row that a server-side hook added, or the refusal names no row, the client receives only a fixed text and `Rows` is empty.
The server then records the reason in its log as a warning.

## Uniqueness pre-check (CheckUniquenessAsync)

A table's UNIQUE constraints are stamped on its generated Entity class as `[UniqueConstraint("PropA", "PropB", Name = "UQ_...")]`, next to `[DbTableMeta]` / `[DbColumnMeta]`.
Like those, it is definition metadata that makes the entity a self-describing document of the DB definition, and the checks below read none of it, being plain generated code.
The one part that does read it is the in-memory store, which has no database behind it and enforces the constraint from this declaration.
The attribute type is emitted when at least one table has a constraint to declare, and whenever the in-memory repository is generated.
C# reverse reads the attribute back, so the constraints round-trip (see [Import and export](import-export.md)).

Every repository contract carries a bulk check driven by the diagram's UNIQUE constraints.
It is declared once on the common surface `IRemoteRepository<TEntity, TKey>`, so every `I{Entity}Repository` (and `I{Entity}RemoteRepository`) provides it through inheritance, whether or not the table has any constraint.

```csharp
Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(
    TEntity entity, CancellationToken cancellationToken = default);
```

For each UNIQUE constraint of the table it asks whether a row with the same value tuple already exists, excluding rows that share this entity's primary key.
Because the same-key row is excluded, the same call is correct both before an insert and before an update.
When the primary key can be null (a value object or `string` key) and has not been assigned yet, which is the normal state of a new row, the exclusion is left out entirely and the check really does search every row.
A value tuple that contains a `null` is checked by the rule of the store's UNIQUE constraint.

| Target | A value tuple that contains `null` |
|---|---|
| The QuickER Repository for SQL Server | Compares NULL as a value, as a SQL Server UNIQUE constraint does: a row that holds NULL in the same members, with the other members equal, is reported as a duplicate, and so is a row whose members are all NULL like this entity's |
| The QuickER Repository for SQLite, EF Core and the in-memory store | Skips the tuple, since SQLite and most other databases accept any number of rows holding NULL. EF Core skips it on SQL Server too, so with EF Core the check does not report a second NULL that SQL Server refuses |

When a constraint covers an excluded column the entity was fetched without ([excluding unbounded binary columns](code-generation-columns.md)), the check queries the stored value once and compares that.
EF Core reads and writes every column, so it compares the entity's own value.

A diagram that declares a UNIQUE constraint the database implements as a filtered unique index (`WHERE col IS NOT NULL`), which accepts any number of NULLs, makes the QuickER Repository for SQL Server report a second NULL that the database would accept.
Import does not produce that diagram, since it reads only true UNIQUE constraints.

> **Note**: the result is advisory.
> The definitive guarantee is the database's own UNIQUE constraint: a concurrent insert between the check and the save can still make the save fail (TOCTOU).
> Use the check to give a friendly message, and keep handling the save exception.

The implementation lives on each backend's repository base class and runs the same expression-tree query (QuickER Repository for each dialect, EF Core, and in-memory), so all of them behave the same.
What a generated repository adds is its constraint table and the bridge to the hook below.

```csharp
var violations = await orders.CheckUniquenessAsync(order);

foreach (var violation in violations)
{
    // ConstraintName = the DDL name (a synthesized UQ_{table}_{columns} name when the diagram sets none, numbered when taken)
    // PropertyNames  = the entity property names that make up the constraint (declaration order)
    Console.WriteLine($"{violation.ConstraintName}: {string.Join(", ", violation.PropertyNames)}");
}
```

### User-defined checks

Rules the diagram cannot express, such as a conditional uniqueness or a cross-table rule, are added through an optional partial method generated on every repository implementation.
While it is unimplemented the call is erased at no cost.

```csharp
public sealed partial class OrderRepository
{
    partial void CollectCustomUniquenessChecks(ref List<UniquenessCheck<OrderEntity>>? checks) =>
        (checks ??= []).Add(static async (entity, cancellationToken) =>
            await SomeLookupAsync(entity, cancellationToken)
                ? new UniquenessViolation("UQ_custom_rule", [nameof(OrderEntity.Code)], "This code is reserved.")
                : null);
}
```

The generated checks run first, then the collected delegates in registration order, and every non-null result joins the returned list.
With remote services the whole check, hooks included, runs in the server-side repository; the HTTP client only forwards the call.

### Edit models: duplicates inside a collection

An edit model whose table declares UNIQUE constraints also declares them in generated code, as a `static readonly` table of `EditModelUniquenessConstraint` (constraint name, member property names, and a compiled accessor for their values) published through the `UniquenessConstraints` property.
`EditModelCollection<T>.Validate()` reads that table and flags values duplicated among the elements themselves, registering an error on the binding property of every member of each duplicated group.
No reflection is involved, exactly like the generated required-field checks.
Value tuples containing a `null` are skipped and deletion targets (`RowState.Removed`) are excluded, matching the database check.
An empty excluded column of a stored row is taken as a value that was not fetched, and is not compared.
With EF Core, a duplicate made by emptying the value of a loaded row is therefore not found here; `CheckUniquenessAsync` and the database find it.

For a root-level list that is not an `EditModelCollection<T>`, call the same helper directly.

```csharp
var valid = EditModelUniquenessValidator.Validate(models);
```

By default the values are compared ordinally (structural equality on the CLR values), so `ABC` and `abc` are not duplicates here even when the database's collation ignores case and refuses the second row on save.
Set `EditModelUniquenessValidator.ValueComparer` once at startup to compare every constraint differently, and override `GetUniquenessValueComparer` in an edit model's partial class to choose a comparer per constraint and per member.
`EditModelUniquenessValueComparer.ForStrings` builds a comparer that compares text, the underlying string of a value object included, with the string comparer you pass, and every other value as before.

```csharp
// Every edit model: compare text without regard to case
EditModelUniquenessValidator.ValueComparer =
    EditModelUniquenessValueComparer.ForStrings(StringComparer.OrdinalIgnoreCase);

// One edit model: the code column tells case apart, the name column does not
public sealed partial class ProductEditModel
{
    protected override IEqualityComparer<object?>? GetUniquenessValueComparer(
        EditModelUniquenessConstraint constraint,
        int memberIndex
    ) =>
        constraint.PropertyNames[memberIndex] == nameof(Name)
            ? EditModelUniquenessValueComparer.ForStrings(StringComparer.OrdinalIgnoreCase)
            : null;   // null: the default structural equality
}
```

A comparer receives each member's confirmed value as it is (the value object itself for a value object column, never a `null`), and its `GetHashCode` has to agree with its `Equals`.
No comparer reproduces a collation exactly: SQL Server ignores trailing spaces when it compares, for one, and a culture-aware comparer differs from it in other details, so the database check and the UNIQUE constraint still have the last word.
The comparer applies to this check only: the in-memory repository's `CheckUniquenessAsync` and its unique constraints on save keep comparing ordinally.

Validating the parent covers the collection.
`parent.Validate(includeChildren: true)` delegates each registered child collection to `EditModelCollection<T>.Validate()`, so the duplicate check among the siblings runs from the root call as well, and `parent.CollectErrors()` returns the duplicate-value errors along with the rest, each under its `Orders[i]` path.
A child collection that a mapper load replaces wholesale is picked up too, because the cascade registry resolves the collection through an accessor at every use rather than capturing the instance it was registered with.

Duplicate-value errors live in a store of their own, separate from input errors (required, conversion, value object, `OnValidate`).
Registering or clearing one kind never touches the other, so a property can carry a conversion error and a duplicate-value error at the same time, and `GetErrors` returns both.
In particular, resolving a duplication and re-validating does not silently drop the "cannot be converted" error left on the same field.
That error only ever comes back through the binding setter, so clearing it would leave an invalid input on screen with `Validate` reporting success.
`HasErrors` covers both stores.

Every error is owned by the check that registered it, and a check only ever adds or removes its own.
A property holds one input-error slot per check (conversion, required, `OnValidate`), so withdrawing one never removes another.

- **The binding setter** owns conversion and value-object errors (`SetConversionError`).
  It is the only thing that can produce them again, so nothing else clears them.
  An input that converts withdraws the setter's error, and when the converted value is not null it withdraws the required check's error as well, because that finding rests on the column's value alone.
  An error the `OnValidate` hook registered stays until the hook runs again, since its condition may span several columns.
  A blank input is never a conversion error: it sets the confirmed value to null and withdraws the setter's own error, and whether null is acceptable is the required check's call.
  This rule holds regardless of value objects and of the column's type (numeric, date/time, bool, binary, string), so a nullable column can be set back to NULL from the screen.
  A new row reads its empty values the same way.
  When the mapper loads an entity that is `Added`, an empty string or an empty byte array of a column that is not a value object becomes null.
  A new row nobody typed into therefore fails the required check instead of saving the entity's initial empty value, and new rows left blank are not reported as duplicates of each other.
  An empty string an `OnEntityCreated` hook sets is read the same way, nullable columns included, and is saved as NULL.
  A stored row's empty values are loaded as they are.
  An excluded unbounded binary column keeps its empty array, which lets a new row be inserted empty and written with a stream afterwards.
- **The required-field check** (generated `ValidateSelf`) registers its missing-input error in its own slot.
  While the property also carries a conversion error, the missing-input error is not reported, so a field that holds unconvertible text never has its message silently relabelled to "is required" instead.
  It clears its own error as soon as the value is present, even when the value was assigned straight to the committed property rather than typed.
- **The two uniqueness checks** each have their own slot on a property, addressed by `DuplicateErrorSource` (`Siblings` for the check among the elements of a collection, `Database` for the check against the stored rows).
  Neither overwrites nor clears the other's slot, so a value that is a duplicate both among its siblings and in the database reports both findings, each disappearing when its own check stops reporting it.
  Validating the graph before a save therefore does not discard what the database check has just reported, and vice versa.
- **Changing a committed value withdraws the `Database` findings** of that edit model, because the check compared the values it held before the edit.
  All of them go, since a composite constraint's verdict rests on every column it covers.
  The `Siblings` findings are left for the next validation to decide.
- **`OnValidate`** owns whatever it registers, in a slot of its own.
  Register an error with `SetValidationError(name, message)` and clear it with `ClearValidationError(name)` (or a null message) once its condition no longer holds.
  Neither touches the conversion error or the missing-input error on the same property, and none of the generated checks clears the hook's error.

When a property carries several errors, `GetErrors` and `CollectErrors` report the conversion error, then the missing-input error, then the hook's error, then the duplicate-value errors.
`ErrorsChanged` is raised only when a message actually changes, so registering the same message again does not redraw the field.

`RevertInput()` rebuilds the input strings and clears every input-error slot (conversion, required, and `OnValidate`) only.
A mapper load goes further and clears the duplicate-value errors of both checks as well, because the values they judged are gone.

### Edit models: checking against the database

When edit models and a repository contract are both generated, each edit model also gets a convenience wrapper.

```csharp
// The repository parameter is I{Entity}RemoteRepository when remote contracts are generated, I{Entity}Repository otherwise
if (await editModel.ValidateUniquenessAsync(repository) != UniquenessCheckResult.Unique)
{
    // Duplicate: the errors are already registered on the binding properties (INotifyDataErrorInfo shows them in the UI)
    // NotConfirmed: the values changed while the query was out; check again after the last edit
}
```

The result is one of three values.
`Unique` means the values were checked and violate no constraint.
`Duplicate` means a violation was found and registered as an error.
`NotConfirmed` means nothing was registered because the values were not confirmed (see below).
Save only after `Unique`.

It builds an entity from the edit model's confirmed values, calls `CheckUniquenessAsync`, and maps each violation's `PropertyNames` back to the binding properties.
Every confirmed value goes onto the entity, so a user-defined check sees the whole row, not only the constraint's columns.
A property with no input that the entity cannot leave empty cannot reach the entity: a value type would hold the CLR default, and a text or binary column that is not nullable would hold its empty initial value.
Neither can a column the edit model leaves out (array and `inet` columns).
A violation that names such a property is dropped, so a constraint over it is not checked, while every other constraint still is.
A violation with no property names, or with names that do not belong to the edit model, becomes a model-level error registered under the empty property name, which `GetErrors(null)` returns.
The duplicate-value errors registered by the previous call are cleared first, so re-checking never leaves stale errors; it clears its own findings only, so what the check among the siblings reported stays.
A model marked for removal returns `Unique` without querying at all, in line with every other read of the validation state.
If a confirmed value is edited, the model is reloaded, or another check starts while the query is out, the call registers nothing and returns `NotConfirmed`: what it found is about values the model no longer holds, so the current values were not confirmed unique.
Run the check again after the last edit.

The errors are registered after the `await`, which puts them on a thread pool thread rather than the caller's, and `ErrorsChanged` fires on that same thread.
A WPF binding marshals the notification back to the UI thread by itself, so the ordinary case needs nothing from you.
A subscriber that updates UI state directly has to marshal it at the call site.

The message comes from `EditModelMessages.DuplicateValue`, a `static Func` taking the constraint's member property names and their display names, both in declaration order.
Branch on the property names to single out one constraint.
A `UniquenessViolation.Message` supplied by a user-defined check wins over it.

### Edit models: checking a whole collection against the database

An `EditModelCollection<T>` of such edit models checks all its rows with one call.

```csharp
var result = await order.Lines.ValidateUniquenessAsync(lineRepository);
```

The rows checked are the ones in the collection when the call starts that are not marked for removal.
Each is checked with its own `ValidateUniquenessAsync`, one at a time and in order, so a row's findings land on that row as above.
The result reads the collection after the last row.
It is `Duplicate` when a row that is still in the collection and not marked for removal keeps a duplicate it registered.
Otherwise it is `NotConfirmed` when such a row was not confirmed: its check returned `NotConfirmed`, it was edited after its check, or it was not checked at all because it was added, or its removal undone, while the rows were being checked.
Otherwise it is `Unique`.
A cancellation or an exception from the repository is thrown as it is, and the rows checked before it keep what they registered.

The rows are compared with the stored rows only, one query per row.
Duplicates among the rows themselves are the job of the [check inside the collection](#edit-models-duplicates-inside-a-collection), so run both before a save.

> **Note**: await the call.
> Between rows it resumes on the caller's context, so waiting for the result synchronously on the UI thread (`.Result`, `.Wait()`) blocks that thread for good.

The edit model's `ValidateUniquenessAsync` and its reference check (see [Checking from edit models](#checking-from-edit-models)) are declared on `IEditModelRepositoryChecks<TRepository>`, which every generated edit model with a repository implements, so a caller that holds edit models of several tables can run them without knowing the concrete types.

### Related pre-checks with the existing API

Uniqueness and references are the pre-checks with generated support (for references, see [Reference pre-check](#reference-pre-check-checkreferencesasync)).
The neighbouring validations are one-liners over the existing API.

```csharp
// Primary key already taken (before an insert)
var taken = await orders.GetByIdAsync(order.OrderId) is not null;

// Foreign key target exists (before saving a child)
var parentExists = await customers.GetByIdAsync(order.CustomerId) is not null;
```

Like the uniqueness check these are advisory: the database's own constraints remain the final authority.

## Reference pre-check (CheckReferencesAsync)

Every repository contract also carries a check that tells whether child rows still use an entity's values, which is what a delete of that row runs into.
It is declared on the common surface next to `CheckUniquenessAsync`, so every `I{Entity}Repository` (and `I{Entity}RemoteRepository`) provides it, whether or not any foreign key references the table.

```csharp
Task<IReadOnlyList<ForeignKeyReference>> CheckReferencesAsync(
    TEntity entity, CancellationToken cancellationToken = default);
```

It takes the entity rather than its key, because a foreign key can reference a unique column other than the primary key, and a composite foreign key references several columns.
A caller that holds only the key reads the row with `GetByIdAsync` first.
The values come from the entity as passed, so an entity that has not been saved is checked by its values too.

For each foreign key whose parent is this table, it asks whether a child row holds the entity's values.
It returns one `ForeignKeyReference` per foreign key that has such rows, in diagram order, and an empty list when nothing references the entity.

| Case | Rule |
|---|---|
| ON DELETE action | Every foreign key is checked, whatever its action. `OnDelete` reports the action the diagram declares (`NoAction`, `Cascade`, `SetNull`, `SetDefault`), as written in the diagram and not folded to what the dialect supports |
| Composite foreign key | A child row counts only when it holds the entity's values in every column pair |
| A child column holding NULL | The child row does not count, since it references nothing |
| A referenced value that is null | The foreign key is not checked, since no child row can reference a value tuple that contains null |
| Self-referencing foreign key | The entity's own row does not count, since deleting the row removes its reference to itself. A new row whose primary key is not set yet excludes nothing |

When a foreign key references an excluded column the entity was fetched without, the check queries the stored value once and uses that.

Values are compared by the store, as `CheckUniquenessAsync` compares them.
The QuickER Repository and EF Core use the database's `=` (its collation, and SQL Server ignoring trailing spaces), and the in-memory store compares ordinally.

```csharp
var references = await customers.CheckReferencesAsync(customer);

foreach (var reference in references)
{
    // ConstraintName     = the foreign key's DDL name (null for a foreign key that has no name in the database)
    // ChildTableName     = the child table that holds the referencing rows
    // ChildPropertyNames = the child's foreign key properties; PropertyNames = this entity's referenced properties (column-pair order)
    // OnDelete           = the ON DELETE action the diagram declares
    Console.WriteLine($"{reference.ChildTableName} ({reference.ConstraintName}): {reference.OnDelete}");
}
```

`ConstraintName` is the name DDL gives the foreign key, a default name when the diagram sets none.
It is null for a foreign key that has no name in the database, so tell such a reference apart by `ChildTableName` and `ChildPropertyNames`.

> **Note**: the result is advisory.
> The definitive guarantee is the database's own foreign key: a child row inserted between the check and the delete still makes the delete fail (TOCTOU).
> Keep handling the save exception.

A reference does not always mean the delete fails.
The database refuses the delete only for `NoAction`.
With `Cascade` it deletes the child rows together with the row, and with `SetNull` or `SetDefault` it clears the child's foreign key columns.
A logical foreign key has no action in the database: `OnDelete` reports the action the diagram declares, but the delete goes through and the child rows keep the values.
Read `OnDelete` to decide whether to refuse the delete, ask the user to confirm it, or let it go through.

The save does not run this check: neither `DeleteAsync` nor a graph save with a removed row calls it.
The database's foreign key already refuses a delete it cannot accept, and the check would add one query per foreign key for every deleted row.
Call it yourself before `DeleteAsync`, or before marking the row with `MarkRemoved()` and calling `SaveAsync`.

The implementation lives on each backend's repository base class and runs the same expression-tree query over each child table (the QuickER Repository for each dialect, EF Core, and in-memory).
What a generated repository adds is its foreign-key table and the bridge to the hook below.
With remote services the whole check runs in the server-side repository; the HTTP client only forwards the call.

### Checking from edit models

When edit models are generated too, each edit model gets the same check, and so does a collection of them.

```csharp
// Before deleting one row
var references = await customerModel.CheckReferencesAsync(customerRepository);

// Before saving a collection with removals: one entry per row that has references
foreach (var entry in await customerModels.CheckReferencesAsync(customerRepository))
{
    Console.WriteLine($"{entry.Model.BindingName}: {entry.References.Count} reference(s)");
}
```

The edit model builds the entity from the values of the stored row, not from its confirmed values.
The rows that reference it hold what is stored, and an edit of the key, or of an alternate key a foreign key references, has not reached the store yet.
Every column the edit model has is copied, so a user-defined check sees the whole stored row.

The stored values are remembered at three points, each when the model holds what the store holds: the mapper's load, the read-back in the mapper's `AcceptSaved`, and `AcceptChanges()`.
They are forgotten when the deletion of the row is saved and when the model becomes a row to insert again.
An edit model keeps them as one array per row next to its confirmed values, so a loaded collection holds one extra array for each row.

| Model | Result |
|---|---|
| Loaded (or saved and accepted) | The references to the stored row, as the repository returns them |
| Loaded and marked for removal | Checked as usual: that is the row whose references matter before the deletion is saved |
| New, created with `new` and never loaded, or whose deletion was saved | An empty list, without a query, since no row can reference a row that is not stored |

Nothing is registered as an error, so decide yourself what to do with the references.
An exception or a cancellation of the query propagates.

The collection's `CheckReferencesAsync` asks about the rows a save would delete.
It takes the rows marked for removal that the collection still lists, in the collection's order, then the rows it set aside with `Remove` (`RemovedItems`), in the order they were removed.
It returns an `EditModelReferences<T>` (the model and its references) for each row that has references, and no partial result when the repository throws.
Rows not marked for removal are not asked about; ask a single row with its own check.
Like the collection's uniqueness check it resumes on the caller's context between rows, so await it rather than waiting for the result synchronously on the UI thread.

The result stays advisory: the database's foreign key remains the final authority.

### User-defined reference checks

References the diagram does not declare, such as a table in another database or a rule over several tables, are added through an optional partial method generated on every repository implementation.
While it is unimplemented the call is erased at no cost.

```csharp
public sealed partial class CustomerRepository
{
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<CustomerEntity>>? checks) =>
        (checks ??= []).Add(static async (entity, cancellationToken) =>
            await HasInvoicesAsync(entity, cancellationToken)
                ? new ForeignKeyReference(
                    null, "invoices", [], [nameof(CustomerEntity.CustomerId)],
                    Message: "This customer has invoices.")
                : null);
}
```

The diagram's foreign keys are checked first, then the collected delegates in registration order, and every non-null result joins the returned list after the diagram's references.
A reference a user-defined check returns leaves `OnDelete` null unless the check sets one, so a null `OnDelete` tells it apart from a diagram foreign key.

### Foreign keys that are not counted

A relationship that has no foreign key to check is not checked either: a many-to-many relationship, one without column pairs, and one whose columns are not in the diagram.
A logical relationship is checked, since its child rows still use the row's values though the database does not hold the foreign key, and so is a relationship excluded from graph save.
Generation also leaves out two kinds of foreign key and reports each with a warning that names it, because the implementation targets could not give the same answer.

- The child table does not have a single-column primary key (a composite key or none). The QuickER Repository and the in-memory store handle only rows with a single-column key.
- A column pair whose child column and referenced column have different C# types. The comparison would need a type conversion, which the translator refuses when it lands on the column and which can match other rows when it narrows the value.

Add such a reference through `CollectCustomReferenceChecks` when you need it.
