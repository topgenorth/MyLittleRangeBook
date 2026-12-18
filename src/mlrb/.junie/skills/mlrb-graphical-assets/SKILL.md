---
name: mlrb-graphical-assets
description: Find and recommend graphical assets for MyLittleRangeBook only. Use when selecting or evaluating UI icons or other visual assets for this project; search Phosphor Icons first and align suggestions with the existing Avalonia resources.
---

# MyLittleRangeBook Graphical Assets

Use this skill only for asset work in the MyLittleRangeBook repository.

## Workflow

1. **Understand the use.** Inspect the relevant screen or component and its surrounding visual conventions. For GUI work, start with `MyLittleRangeBook.GUI/Assets/Icons.axaml`, its resource consumers, and the GUI project configuration. Identify what the asset should communicate and where it will appear.
2. **Search Phosphor.** Start at the official [Phosphor Icons search page](https://phosphoricons.com/?q). Search the intended concept and useful synonyms; compare candidates in context and at the size they will be used. Verify each icon's exact official name and available weight on the site rather than relying on memory.
3. **Recommend a focused shortlist.** Lead with the best fit and give up to three options. For each, include the exact Phosphor name, a link to its official listing or search result, the proposed UI use, why its meaning fits, and any ambiguity or drawback. Recommend a weight that matches nearby icons; consider whether a standalone icon needs a visible label for clarity.
4. **Preview and confirm before integration.** Before adding an icon to the GUI project, show the user a small rendered preview at or near its intended display size, in its intended context where practical, and ask them to confirm that it is appropriate. Do not add or use the icon in the application until they explicitly approve it. If you cannot render a preview, explain that and ask how they would like to review it rather than integrating it without confirmation.
5. **Integrate the approved icon.** For a GUI implementation, after the user's explicit approval, add a uniquely keyed `<StreamGeometry>` to the matching group in `MyLittleRangeBook.GUI/Assets/Icons.axaml`, following the `PhosphorIcons.<Name><Weight>` convention. Use geometry data Avalonia can parse and render; do not paste a complete SVG document into a `StreamGeometry`, and ensure stroked artwork is represented in a form the consuming control can display. The selected icon is not integrated until its asset is included in the GUI project and the view uses it.
6. **Consume the resource in the view.** The GUI already merges `Assets/Icons.axaml` in `App.axaml`, and `MyLittleRangeBook.GUI.csproj` includes files under `Assets` as `AvaloniaResource`; a new icon in the existing dictionary normally needs no additional registration. Reference its key in the relevant `.axaml` view, matching nearby usage: for example, `<PathIcon Data="{DynamicResource PhosphorIcons.ExampleLight}" />` for a menu icon or `Content="{DynamicResource PhosphorIcons.ExampleLight}"` for a toolbar button. Inspect the target control and follow its established presentation pattern.
7. **Validate the integration.** Build the GUI project and check the affected view so the resource resolves and the icon renders at the intended size, alignment, and theme. Check the Phosphor MIT license and retain applicable license notices when copying icon data.
8. **Keep the scope clear.** Prefer Phosphor for icon searches. If it has no suitable option for the requested visual, say so and ask before recommending another source. A recommendation-only request does not authorize project changes; when GUI implementation is requested, get explicit approval of the preview before including and using the selected icon as described above.

Choose icons for the specific meaning of the control or content, not merely because MyLittleRangeBook is about firearms and range sessions. Avoid recommending a visually similar symbol when it could mislead users.