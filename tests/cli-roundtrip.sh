#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
DOTNET_BIN="${DOTNET_BIN:-dotnet}"
CLI="${1:-src/FoxOffice.Cli/bin/Release/net10.0/foxoffice.dll}"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
python3 -c 'import sys; open(sys.argv[1], "wb").write(bytes((i * 17) % 256 for i in range(70000)))' "$TMP/source.bin"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" block-create --output "$TMP/block.foxblock" --bucket 1 --password-stdin "$TMP/source.bin"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" block-inspect --input "$TMP/block.foxblock" --password-stdin --json > "$TMP/block.json"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" block-extract --input "$TMP/block.foxblock" --output-dir "$TMP/block-out" --password-stdin
cmp "$TMP/source.bin" "$TMP/block-out/000-source.bin"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" depth-create --input "$TMP/source.bin" --output "$TMP/depth.foxblock" --bucket 1 --password-stdin > "$TMP/depth-create.json"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" depth-verify --input "$TMP/depth.foxblock" --password-stdin > "$TMP/depth-verify.json"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" block-extract --input "$TMP/depth.foxblock" --output-dir "$TMP/depth-out" --password-stdin
cmp "$TMP/source.bin" "$TMP/depth-out/000-00-original.bin"
if printf 'wrong password\n' | "$DOTNET_BIN" "$CLI" depth-verify --input "$TMP/depth.foxblock" --password-stdin >/dev/null 2>&1; then
  echo 'wrong password was accepted' >&2
  exit 1
fi
python3 -c 'import json,sys; assert len(json.load(open(sys.argv[1]))["entries"]) == 1; assert json.load(open(sys.argv[2]))["valid"] is True' "$TMP/block.json" "$TMP/depth-verify.json"
printf 'A,B,C\n2,3,=A2+B2\n4,5,=SUM(A2:B3)\n' > "$TMP/formula.csv"
"$DOTNET_BIN" "$CLI" formula-calc --input "$TMP/formula.csv" --output "$TMP/calculated.csv"
python3 -c 'import csv,sys; rows=list(csv.reader(open(sys.argv[1]))); assert rows[1][2]=="5" and rows[2][2]=="14"' "$TMP/calculated.csv"
printf 'foxoffice integration password\nanother strong password\n' | "$DOTNET_BIN" "$CLI" vault-create --output "$TMP/test.foxvault" --bucket 1 --decoy --password-stdin "$TMP/source.bin"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" vault-list --input "$TMP/test.foxvault" --password-stdin --json > "$TMP/vault.json"
printf 'another strong password\n' | "$DOTNET_BIN" "$CLI" vault-list --input "$TMP/test.foxvault" --password-stdin --json > "$TMP/decoy.json"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" vault-extract --input "$TMP/test.foxvault" --output-dir "$TMP/vault-out" --password-stdin
cmp "$TMP/source.bin" "$TMP/vault-out/000-source.bin"
printf '{"Version":1,"Slides":[{"Title":"CLI deck","Body":"First line\\nSecond line"}]}' > "$TMP/deck.fodeck"
"$DOTNET_BIN" "$CLI" pptx-create --input "$TMP/deck.fodeck" --output "$TMP/deck.pptx"
"$DOTNET_BIN" "$CLI" pptx-read --input "$TMP/deck.pptx" --output "$TMP/read.fodeck"
python3 -c 'import json,sys; d=json.load(open(sys.argv[1])); assert d["Slides"][0]["Title"]=="CLI deck" and "Second line" in d["Slides"][0]["Body"]' "$TMP/read.fodeck"
python3 - "$TMP/a.pdf" "$TMP/b.pdf" <<'PY'
import sys
for path,text in zip(sys.argv[1:],('Hello CLI','Second PDF')):
 objects=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',b'<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>']
 stream=f'BT /F1 12 Tf 50 750 Td ({text}) Tj ET'.encode(); objects.append(b'<< /Length '+str(len(stream)).encode()+b' >>\nstream\n'+stream+b'\nendstream')
 data=b'%PDF-1.4\n'; offsets=[0]
 for i,obj in enumerate(objects,1): offsets.append(len(data)); data+=f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n'
 xref=len(data); data+=f'xref\n0 {len(objects)+1}\n'.encode()+b'0000000000 65535 f \n'
 for at in offsets[1:]: data+=f'{at:010d} 00000 n \n'.encode()
 data+=f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode(); open(path,'wb').write(data)
PY
"$DOTNET_BIN" "$CLI" pdf-merge --output "$TMP/merged.pdf" "$TMP/a.pdf" "$TMP/b.pdf"
"$DOTNET_BIN" "$CLI" pdf-extract --input "$TMP/merged.pdf" --output "$TMP/page.pdf" --pages 2
"$DOTNET_BIN" "$CLI" pdf-rotate --input "$TMP/page.pdf" --output "$TMP/rotated.pdf" --pages 1 --angle 90
"$DOTNET_BIN" "$CLI" pdf-text --input "$TMP/merged.pdf" --output "$TMP/pdf.txt"
"$DOTNET_BIN" "$CLI" pdf-stamp --input "$TMP/merged.pdf" --output "$TMP/stamped.pdf" --text CONFIDENTIAL --page-numbers
"$DOTNET_BIN" "$CLI" pdf-text --input "$TMP/stamped.pdf" --output "$TMP/stamped.txt"
python3 -c 'import sys; text=open(sys.argv[1]).read(); assert "CONFIDENTIAL" in text and "1 / 2" in text' "$TMP/stamped.txt"
"$DOTNET_BIN" "$CLI" pdf-protect --input "$TMP/page.pdf" --output "$TMP/protected.pdf" --password-stdin <<'SECRETS'
user-password
owner-password

SECRETS
printf 'user-password\n' | "$DOTNET_BIN" "$CLI" pdf-text --input "$TMP/protected.pdf" --password-stdin > "$TMP/protected.txt"
python3 -c 'import sys; assert "Hello CLI" in open(sys.argv[1]).read(); assert "Second PDF" in open(sys.argv[2]).read()' "$TMP/pdf.txt" "$TMP/protected.txt"
mkdir "$TMP/index-root"; cp "$TMP/a.pdf" "$TMP/deck.pptx" "$TMP/index-root/"; printf 'unique searchable phrase\n' > "$TMP/index-root/note.txt"
"$DOTNET_BIN" "$CLI" index-build --root "$TMP/index-root" --output "$TMP/index.foxindex"
"$DOTNET_BIN" "$CLI" index-search --index "$TMP/index.foxindex" --query 'unique phrase' --json > "$TMP/hits.json"
python3 -c 'import json,sys; assert json.load(open(sys.argv[1]))["Entries"][0]["Name"]=="source.bin"; assert json.load(open(sys.argv[2]))["Entries"]==[]; assert len(json.load(open(sys.argv[3])))==1' "$TMP/vault.json" "$TMP/decoy.json" "$TMP/hits.json"
if printf 'wrong password\n' | "$DOTNET_BIN" "$CLI" vault-list --input "$TMP/test.foxvault" --password-stdin >/dev/null 2>&1; then echo 'wrong vault password accepted' >&2; exit 1; fi
printf 'Dear {{Name}}\nPlan: {{Plan}}\n' > "$TMP/template.txt"; printf 'Name,Plan\nAlice,Premium\n' > "$TMP/merge.csv"
"$DOTNET_BIN" "$CLI" docx-create --input "$TMP/template.txt" --output "$TMP/template.docx"
"$DOTNET_BIN" "$CLI" mail-merge --template "$TMP/template.docx" --csv "$TMP/merge.csv" --output-dir "$TMP/merged-docs" --name-column Name > "$TMP/merge.json"
"$DOTNET_BIN" "$CLI" docx-read --input "$TMP/merged-docs/Alice.docx" --output "$TMP/merged.txt"
"$DOTNET_BIN" "$CLI" history-capture --input "$TMP/source.bin" --history "$TMP/history" --comment initial > "$TMP/version.json"
"$DOTNET_BIN" "$CLI" history-verify --history "$TMP/history"
python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["Id"])' "$TMP/version.json" > "$TMP/version-id"
VERSION_ID="$(<"$TMP/version-id")"
"$DOTNET_BIN" "$CLI" history-restore --history "$TMP/history" --id "$VERSION_ID" --output "$TMP/history-restored.bin"
cmp "$TMP/source.bin" "$TMP/history-restored.bin"
python3 -c 'import sys; text=open(sys.argv[1]).read(); assert "Dear Alice" in text and "Plan: Premium" in text' "$TMP/merged.txt"
"$DOTNET_BIN" "$CLI" comment-add --input "$TMP/merged-docs/Alice.docx" --output "$TMP/reviewed.docx" --anchor Alice --author Tester --comment Reviewed
"$DOTNET_BIN" "$CLI" comment-list --input "$TMP/reviewed.docx" > "$TMP/comments.json"
python3 -c 'import json,sys; data=json.load(open(sys.argv[1])); assert len(data)==1 and data[0]["Text"]=="Reviewed"' "$TMP/comments.json"
"$DOTNET_BIN" "$CLI" privacy-scrub --input "$TMP/reviewed.docx" --output "$TMP/privacy.docx" > "$TMP/privacy-report.json"
"$DOTNET_BIN" "$CLI" comment-list --input "$TMP/privacy.docx" > "$TMP/clean-comments.json"
python3 -c 'import json,sys; assert json.load(open(sys.argv[1]))==[]' "$TMP/clean-comments.json"
printf 'Group,Value\nA,2\nA,3\nB,4\n' > "$TMP/pivot.csv"
"$DOTNET_BIN" "$CLI" pivot --input "$TMP/pivot.csv" --output "$TMP/pivot-out.csv" --group Group --value Value --aggregate Sum
python3 -c 'import sys; text=open(sys.argv[1]).read(); assert "A,5" in text and "B,4" in text' "$TMP/pivot-out.csv"
"$DOTNET_BIN" "$CLI" scan "$TMP/source.bin" > "$TMP/scan.json"
python3 -c 'import hashlib,json,sys; data=open(sys.argv[1],"rb").read(); report=json.load(open(sys.argv[2])); assert report["Length"]==len(data) and report["Sha256"].lower()==hashlib.sha256(data).hexdigest()' "$TMP/source.bin" "$TMP/scan.json"
echo 'FoxOffice CLI integration: PASS'
