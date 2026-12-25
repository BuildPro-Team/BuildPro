"""Export only numeric test counters from the two backend TRX result directories."""

import json
from pathlib import Path
import sys
import xml.etree.ElementTree as ET


RESULT_DIRECTORIES = (
    Path('backend/tests/BuildPro.UnitTests/TestResults'),
    Path('backend/tests/BuildPro.IntegrationTests/TestResults'),
)
COUNTERS = ('total', 'executed', 'passed', 'failed', 'error', 'timeout', 'aborted', 'notExecuted')
NAMESPACE = {'trx': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}


def summarize():
    summary = {'reports': 0, **dict.fromkeys(COUNTERS, 0)}
    for directory in RESULT_DIRECTORIES:
        for path in sorted(directory.glob('identity*.trx')):
            if not path.is_file() or path.is_symlink():
                continue
            try:
                root = ET.parse(path).getroot()
                counters = root.find('trx:ResultSummary/trx:Counters', NAMESPACE)
                if counters is None:
                    raise ValueError('Missing counters')
                values = {name: int(counters.attrib[name]) for name in COUNTERS}
                if any(value < 0 for value in values.values()):
                    raise ValueError('Negative count')
            except (OSError, ET.ParseError, ValueError, KeyError):
                raise SystemExit('Could not safely summarize a test report.') from None
            summary['reports'] += 1
            for name, value in values.items():
                summary[name] += value
    return summary


if __name__ == '__main__':
    if len(sys.argv) != 2:
        raise SystemExit('Usage: summarize_trx.py OUTPUT_JSON')
    summary = summarize()
    with Path(sys.argv[1]).open('x', encoding='utf-8') as output:
        json.dump(summary, output, indent=2)
        output.write('\n')
