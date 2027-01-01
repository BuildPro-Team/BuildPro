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
        # Each expected test project must produce evidence. Do not turn a missing
        # directory/report into a successful all-zero summary.
        if directory.is_symlink() or not directory.is_dir():
            raise SystemExit('Expected test report is missing.')
        try:
            candidates = sorted(directory.glob('identity*.trx'))
        except OSError:
            raise SystemExit('Could not safely summarize a test report.') from None
        reports = [path for path in candidates if path.is_file() and not path.is_symlink()]
        if not reports:
            raise SystemExit('Expected test report is missing.')

        for path in reports:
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

    if summary['total'] <= 0 or summary['executed'] <= 0:
        raise SystemExit('No tests were executed.')
    return summary


if __name__ == '__main__':
    if len(sys.argv) != 2:
        raise SystemExit('Usage: summarize_trx.py OUTPUT_JSON')
    summary = summarize()
    with Path(sys.argv[1]).open('x', encoding='utf-8') as output:
        json.dump(summary, output, indent=2)
        output.write('\n')
