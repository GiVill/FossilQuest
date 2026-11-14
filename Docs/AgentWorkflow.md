# Project workflow

Git is manual-only in this project, at the user's explicit request.

- Do not invoke Git, Git LFS, status, diff, snapshots, staging, commits, or
  repository maintenance during ordinary Blender, Unity, or coding work.
  Use Git only when the user explicitly requests a Git operation.
- Repository metadata is preserved in `.git-manual`, with automatic `.git`
  discovery suspended. Do not create `.git`, run `git init`, rename metadata
  back to `.git`, or enable automatic Git integration without explicit user
  authorization.
- For an explicitly requested Git operation, use
  `Tools/Maintenance/git-manual.ps1` followed by the normal Git arguments.
  Keep the repository in manual mode during that operation.
- Do not delete `.git-manual`; it contains history, branches and LFS objects.

Blender and Unity files remain in their normal project locations.

## Organization

- Read `Docs/ProjectStatus.md` before changing gameplay or model assets and
  `Docs/Tools.md` before running a development utility.
- Keep Unity C# code under `Assets/Scripts`, grouped by responsibility. Editor
  tools belong under `Assets/Scripts/Editor`; external Python/PowerShell tools
  belong under `Tools` and must not be imported into Assets.
- Keep UI under `Assets/UI`, configuration assets under `Assets/Settings`, and
  runtime assets in their corresponding Models, Prefabs, Materials and other
  existing folders. SDK-specific Resources/XR locations remain intact.
- Move each Unity asset or folder together with its `.meta`. Preserve GUIDs,
  assembly boundaries, namespaces and model transforms; update literal paths
  used by tools and documentation.
- Keep guides in Docs, with AGENTS.md as the root entry point. Consult
  `Docs/ProjectStructure.md` for the current layout.
- Do not retain temporary probes, validators, backups or obsolete prototypes.
  Never force deletion of files held open by the active Unity Editor.
