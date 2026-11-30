from pathlib import Path
import sys

root = Path(__file__).resolve().parents[1]
extensions = {'.cs', '.fs', '.axaml', '.csproj', '.fsproj'}
failures = []

def has_comment(text):
    state = 'normal'
    escaped = False
    index = 0
    while index < len(text):
        char = text[index]
        nxt = text[index + 1] if index + 1 < len(text) else ''
        if state in {'single', 'double'}:
            if escaped:
                escaped = False
            elif char == '\\':
                escaped = True
            elif (state == 'single' and char == "'") or (state == 'double' and char == '"'):
                state = 'normal'
            index += 1
            continue
        if char == "'":
            state = 'single'
        elif char == '"':
            state = 'double'
        elif (char == '/' and nxt == '/') or (char == '/' and nxt == '*') or text.startswith('<!--', index):
            return True
        index += 1
    return False

for path in root.rglob('*'):
    if not path.is_file() or any(part in {'bin', 'obj', '.git'} for part in path.parts):
        continue
    rel = path.relative_to(root).as_posix()
    if path.suffix not in extensions:
        continue
    text = path.read_text(encoding='utf-8-sig', errors='ignore')
    if has_comment(text):
        failures.append(f'{rel}: source comment')
    lowered_name = path.name.lower()
    if lowered_name.endswith('.tests.csproj') or lowered_name.endswith('.tests.fsproj') or '.tests/' in rel.lower():
        failures.append(f'{rel}: unit test project location')
    if '[Fact]' in text or '[Theory]' in text or '[Test]' in text or 'Xunit' in text or 'NUnit' in text:
        failures.append(f'{rel}: unit test construct')

if failures:
    print('\n'.join(failures), file=sys.stderr)
    sys.exit(1)
print('coding standards passed')
