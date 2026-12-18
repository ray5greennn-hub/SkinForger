"""sprites.json 的字段名，两边必须一个字不差。

    python -I Analysis/sheet-schema-parity.py

A cut-up page is WRITTEN by SkinForger.Core (Modules\\SkinPackages\\OtherSheetDump.cs, by hand, because
Core has no reference to the Main) and READ by the Main (Pure\\SpriteSheet.cs, through
System.Text.Json's JsonPropertyName attributes). Nothing connects the two but the spelling of six
field names, and System.Text.Json answers a name it does not know with a default value rather than an
error -- so a rename on either side makes every cut-up page stop being replaced, in total silence.

This is the third tool of its kind (method names, parameter names, field names). Same rule as the
others: it must converge to "0 unexplained", and a name only one side has is a failure, not a note.
"""

import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MAIN = os.path.dirname(HERE)


def _pick(*paths):
    """同一份工具在两种布局下都能跑：私有开发目录，以及公开仓库的 src/。"""
    for candidate in paths:
        if os.path.exists(candidate):
            return candidate
    return paths[0]


READER = os.path.join(MAIN, 'Pure', 'SpriteSheet.cs')
WRITER = _pick(os.path.join(os.path.dirname(MAIN), 'SkinForgerCore-20261114', 'Modules',
                            'SkinPackages', 'OtherSheetDump.cs'),
               os.path.join(os.path.dirname(MAIN), 'core', 'Modules',
                            'SkinPackages', 'OtherSheetDump.cs'))

# The name of the file itself is a contract too: the Main looks for exactly this one.
SHEET_FILE = 'sprites.json'


def read(path):
    with open(path, encoding='utf-8') as handle:
        return handle.read()


def main():
    missing_files = [p for p in (READER, WRITER) if not os.path.exists(p)]
    if missing_files:
        for path in missing_files:
            print('MISSING  ' + path)
        return 1

    reader_source = read(READER)
    writer_source = read(WRITER)

    # What the Main reads: every [JsonPropertyName("x")] in SpriteSheet.cs.
    wanted = set(re.findall(r'JsonPropertyName\("([^"]+)"\)', reader_source))
    # What Core writes: every  "x":  it puts into the file.
    written = set(re.findall(r'\\"([A-Za-z_][\w]*)\\"\s*:', writer_source))

    problems = []

    only_read = sorted(wanted - written)
    only_written = sorted(written - wanted)
    for name in only_read:
        problems.append(f'the Main reads "{name}" and Core never writes it '
                        '-- that field silently comes back as 0 or empty')
    for name in only_written:
        problems.append(f'Core writes "{name}" and the Main reads no such field '
                        '-- that value is silently thrown away')

    # The file name, on both sides.
    reader_file = re.search(r'FileName\s*=\s*"([^"]+)"', reader_source)
    writer_file = re.search(r'SheetFile\s*=\s*"([^"]+)"', writer_source)
    for label, found in (('Main SpriteSheet.FileName', reader_file),
                         ('Core OtherSheetDump.SheetFile', writer_file)):
        if found is None:
            problems.append(f'{label} could not be read out of the source')
        elif found.group(1) != SHEET_FILE:
            problems.append(f'{label} is "{found.group(1)}", not "{SHEET_FILE}"')

    print(f'sprites.json: {len(wanted)} field(s) the Main reads, {len(written)} Core writes')
    print('  ' + ', '.join(sorted(wanted)))
    if not problems:
        print('0 unexplained.')
        return 0
    print()
    for problem in problems:
        print('  BREAK  ' + problem)
    print(f'\n{len(problems)} unexplained.')
    return 1


if __name__ == '__main__':
    sys.exit(main())
