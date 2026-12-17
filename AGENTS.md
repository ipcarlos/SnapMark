# AGENTS.md

Basic rules for anyone (person or AI) changing SnapMark. They apply to the whole app.

SnapMark is a Windows screenshot and annotation tool: C#, WPF, .NET 10. See [Project layout](README.md#project-layout).

## How the app behaves

1. **Hover previews, click applies.** Colors, borders, backgrounds and fonts show on the real content while the pointer is over them. Leaving restores the chosen value. A preview never creates an undo step and is never copied, saved or exported.
2. **Actions feel instant.** Close or respond first. Never keep the user waiting just to show a success message.
3. **Every edit can be undone.** One action is one `Ctrl + Z`, including a full slider drag or a change to several shapes.
4. **Style changes apply to the whole selection.** Each selected shape takes the settings it supports.
5. **Only show what applies.** The toolbar shows the settings of the active tool or selection.
6. **`Esc` goes one step back.** It closes the panel in front, cancels the current action or clears the selection.
7. **Never lose the user's work.** Opening, pasting or dropping an image does not replace the one being edited.

## How it looks

1. **Dark interface, one accent.** Blue `#3B82F6` marks the main action and the active item. On buttons, red is only for cancel, close or delete.
2. **Buttons look like buttons** and react to hover.
3. **Reuse the shared styles** in `App.xaml` and the controls in `UI/` before creating new ones.
4. **Handles and guides must be visible on any image**, light or dark.

## Text

1. **Everything is in English and Spanish.** Visible text goes in `Localization.cs`, always with both languages, and changes without restarting.
2. **Tooltips include the shortcut** when there is one.
3. **New shortcuts are added to `README.md`.**

## Privacy

1. **Images and text stay on the computer.** Nothing is uploaded unless the user confirms it.
2. **No accounts, no analytics.**

## Code

1. Code and comments are in English. Comments explain why, not what.
2. `Core/` holds image and system logic, `Editor/` the editor, `Overlay/` the capture screens and `UI/` the shared controls.
3. Sizes and positions of shapes are in image pixels, never screen pixels.
4. Build with `.\build.ps1`. Do not commit `bin/`, `obj/`, `publish/` or `dist/`.
5. Only publish a release or change the version when asked. Steps: [Publish a signed update](README.md#publish-a-signed-update).
