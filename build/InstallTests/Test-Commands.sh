#!/usr/bin/env bash
# Checks an installed oskhtmltopdf command from scratch, in an empty folder: version, help and license, install-browser,
# pdf with cover, table of contents, outline and headers, image, Italian messages, batch mode with pdf and image, and no
# browser process left at the end. Used by build/Test-Install.ps1 for the single-file executable and for the dotnet tool.
#
# Usage: Test-Commands.sh <command>
# Exit code 0 if every check passed; the first failed check stops the script with 1.

set -u

COMMAND="$1"
WORKFOLDER="$(mktemp -d)"
BROWSERPROCESS='chrome-headless-shell'

fail()
{
    echo "FAILED: $1" >&2
    exit 1
}

pass()
{
    echo "OK: $1"
}

# Runs the command and checks its exit code: run <expected code> <arguments...>; the output goes to the file "last.log"
run()
{
    local expected="$1"
    shift
    "$COMMAND" "$@" > last.out 2> last.log
    local code=$?
    [ "$code" -eq "$expected" ] || { cat last.log >&2; fail "exit code $code instead of $expected: $*"; }
}

# Checks the signature of a file: has_signature <file> <hexadecimal bytes>
has_signature()
{
    [ "$(head -c $((${#2} / 2)) "$1" | od -An -tx1 | tr -d ' \n')" = "$2" ]
}

cd "$WORKFOLDER" || fail 'work folder'

# Version, help and license, without browser
run 0 --version
grep -q 'chrome-headless-shell' last.out || fail '--version without the browser build'
pass "--version: $(head -n 1 last.out)"

run 0 --language it --help
grep -q 'Converte pagine HTML' last.out || fail 'help in Italian'
run 0 pdf --help
grep -q -- '--header-html' last.out || fail 'help of pdf'
pass 'help in English and Italian'

run 0 --license
grep -q 'Redistribution and use' last.out || fail '--license without LICENSE'
grep -q 'PuppeteerSharp' last.out || fail '--license without the notices'
grep -q 'License notice for' last.out || fail '--license without the notices of .NET'
pass '--license'

# Browser downloaded into the cache of the user, found by the next commands without options
run 0 install-browser
BROWSER="$(tr -d '\r' < last.out)"
[ -x "$BROWSER" ] || fail "browser not installed: $BROWSER"
pass "install-browser: $BROWSER"

# Sample pages
cat > cover.html <<'EOF'
<!DOCTYPE html><html><head><meta charset="utf-8"><title>Cover</title></head>
<body><h1 style="margin-top: 300px; text-align: center">Installation test</h1></body></html>
EOF
for chapter in one two
do
    {
        echo "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Chapter $chapter</title></head><body>"
        echo "<h1>Chapter $chapter</h1><h2>First part</h2>"
        for paragraph in $(seq 1 60); do echo '<p>Lorem ipsum dolor sit amet, consectetur adipiscing elit.</p>'; done
        echo '<h2>Second part</h2><p>Àèìòù ΑΒΓ АБВ</p></body></html>'
    } > "chapter-$chapter.html"
done

# PDF with cover, table of contents, outline, text header and footer
run 0 --language en pdf --header-left '[section]' --header-line --footer-center '[page]/[topage]' --dump-outline outline.xml \
    cover cover.html toc chapter-one.html chapter-two.html book.pdf
has_signature book.pdf 25504446 || fail 'book.pdf is not a PDF'
grep -q 'title="Second part"' outline.xml || fail 'outline without the headings'
grep -q 'title="Table of Contents"' outline.xml || fail 'outline without the table of contents'
grep -q 'Warning' last.log && { cat last.log >&2; fail 'warnings in the conversion'; }
pass "pdf with cover, toc, outline and headers ($(stat -c %s book.pdf) bytes)"

# Image
run 0 image --width 800 chapter-one.html chapter.png
has_signature chapter.png 89504e47 || fail 'chapter.png is not a PNG'
run 0 image chapter-one.html chapter.webp
has_signature chapter.webp 52494646 || fail 'chapter.webp is not a WebP'
pass 'image'

# Messages in Italian, error of the conversion
run 1 --language it pdf missing.html missing.pdf
grep -q 'Errore:' last.log || fail 'error not in Italian'
[ -e missing.pdf ] && fail 'output written after an error'
pass 'messages in Italian, exit code 1'

# Batch mode: one browser, an invalid line does not stop the batch, exit code of the first failed line
printf '%s\n' '# PDF documents' 'chapter-one.html batch-one.pdf' '' '--margin-top abc chapter-one.html batch-bad.pdf' \
    'cover cover.html chapter-two.html batch-two.pdf' > batch.txt
"$COMMAND" --language en pdf --read-args-from-stdin --footer-center '[page]' < batch.txt > last.out 2> last.log
code=$?
[ "$code" -eq 2 ] || { cat last.log >&2; fail "batch pdf: exit code $code instead of 2"; }
has_signature batch-one.pdf 25504446 && has_signature batch-two.pdf 25504446 || fail 'batch pdf: outputs missing'
[ "$(grep -c '^Browser:' last.log)" -eq 1 ] || fail 'batch pdf: browser started more than once'
grep -q '^line 4: Error:' last.log || fail 'batch pdf: error without the line number'
grep -q 'Conversions: 3, failed: 1.' last.log || fail 'batch pdf: summary'
pass 'batch pdf: one browser, line 4 failed, exit code 2'

printf '%s\n' 'chapter-one.html batch-one.png' 'chapter-two.html batch-two.jpg' > batch.txt
"$COMMAND" --language en image --read-args-from-stdin --width 640 < batch.txt > last.out 2> last.log
code=$?
[ "$code" -eq 0 ] || { cat last.log >&2; fail "batch image: exit code $code"; }
has_signature batch-one.png 89504e47 && has_signature batch-two.jpg ffd8ff || fail 'batch image: outputs missing'
[ "$(grep -c '^Browser:' last.log)" -eq 1 ] || fail 'batch image: browser started more than once'
pass 'batch image'

# No process of the browser left, zombies included (the container runs with an init process)
if grep -qs "$BROWSERPROCESS" /proc/[0-9]*/comm
then
    fail 'browser processes left'
fi
pass 'no browser process left'

echo 'ALL CHECKS PASSED'
