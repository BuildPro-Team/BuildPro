from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch


import summarize_trx as MODULE


class SummaryTests(unittest.TestCase):
    def test_summary_exports_only_counters_from_expected_reports(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(
            MODULE, 'RESULT_DIRECTORIES', (Path(tmp) / 'unit', Path(tmp) / 'integration')
        ):
            expected = MODULE.RESULT_DIRECTORIES[0] / 'identity_fixture.trx'
            expected.parent.mkdir(parents=True)
            counters = ' '.join(f'{name}="1"' for name in MODULE.COUNTERS)
            expected.write_text(f'''<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                <ResultSummary><Counters {counters}/><Output><StdOut>private fixture text</StdOut></Output></ResultSummary>
                <Results><UnitTestResult testName="private fixture name"/></Results>
                </TestRun>''')
            (expected.parent / 'unrelated.trx').write_text('invalid')
            (Path(tmp) / 'identity_fixture.trx').write_text('invalid')
            summary = MODULE.summarize()
            self.assertEqual({'reports': 1, **dict.fromkeys(MODULE.COUNTERS, 1)}, summary)

    def test_malformed_report_fails_without_disclosing_content(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(
            MODULE, 'RESULT_DIRECTORIES', (Path(tmp) / 'unit', Path(tmp) / 'integration')
        ):
            expected = MODULE.RESULT_DIRECTORIES[0] / 'identity_fixture.trx'
            expected.parent.mkdir(parents=True)
            expected.write_text('<broken>private fixture text')
            with self.assertRaisesRegex(SystemExit, '^Could not safely summarize a test report.$'):
                MODULE.summarize()


if __name__ == '__main__':
    unittest.main()
