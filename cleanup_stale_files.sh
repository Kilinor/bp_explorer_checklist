#!/bin/sh
# Removes files that older versions of this project kept in Assets/Scripts but that now live elsewhere
# (or were deleted). Leaving them in place makes Unity compile two copies of the same types (CS0436 / CS1061).
# Run from the repo root:  sh cleanup_stale_files.sh
cd "$(dirname "$0")/Assets/Scripts" || exit 1
for f in ChecklistModels BPTrigger BPSaveReader BPEvent StartIconDetector LiveSplitClient; do
  rm -fv "$f.cs" "$f.cs.meta"
done
echo "done - switch back to Unity and let it recompile"
