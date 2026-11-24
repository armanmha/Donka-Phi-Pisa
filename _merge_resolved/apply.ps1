# Merges origin/main (Aaron's van shop) into paolo/tp-tree-objective and fills in the 3 resolved files.
# Run from the repo root:  powershell -ExecutionPolicy Bypass -File _merge_resolved\apply.ps1
$ErrorActionPreference = "Stop"
git checkout paolo/tp-tree-objective
git fetch origin
git merge origin/main --no-edit   # stops with 3 conflicts; that's expected
$ErrorActionPreference = "Continue"
Copy-Item _merge_resolved\PaddlePieceSpawner.cs Assets\SourceFiles\Scripts\Objectives\OldPaddle\PaddlePieceSpawner.cs -Force
Copy-Item _merge_resolved\ObjectivesHUD.cs      Assets\SourceFiles\Scripts\Objectives\ObjectivesHUD.cs -Force
Copy-Item _merge_resolved\PledgeVan.cs          Assets\SourceFiles\Scripts\Props\PledgeVan.cs -Force
git add Assets/SourceFiles/Scripts/Objectives/OldPaddle/PaddlePieceSpawner.cs Assets/SourceFiles/Scripts/Objectives/ObjectivesHUD.cs Assets/SourceFiles/Scripts/Props/PledgeVan.cs
git status --short | Select-String "^(UU|AA|DU|UD) "   # should print nothing
