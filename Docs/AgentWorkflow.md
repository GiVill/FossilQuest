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
