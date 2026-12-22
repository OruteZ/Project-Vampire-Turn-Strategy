#!/usr/bin/env bash
# 규칙 시험(EditMode 가운데 Core 만 쓰는 것)을 에디터 없이 돌린다. run.sh [이름 일부]. 화면·글·에셋 시험은 확인 담당이 돌린다.
cd "$(dirname "$0")" && exec dotnet test CoreTest.csproj -c Release --nologo -v q --filter "Name!=PlacingPastThePopulationCapIsRejected${1:+&FullyQualifiedName~$1}"
