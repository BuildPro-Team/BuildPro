from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch


import summarize_trx as MODULE


class SummaryTests(unittest.TestCase):
    @staticmethod
    def write_report(path, overrides=None):
        counters = {
            'total': 1,
            'executed': 1,
            'passed': 1,
            'failed': 0,
            'error': 0,
            'timeout': 0,
            'aborted': 0,
            'notExecuted': 0,
        }
        if overrides:
            counters.update(overrides)
        attributes = ' '.join(f'{name}="{value}"' for name, value in counters.items())
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(
            f'''<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                <ResultSummary><Counters {attributes}/><Output><StdOut>private fixture text</StdOut></Output></ResultSummary>
                <Results><UnitTestResult testName="private fixture name"/></Results>
                </TestRun>'''
        )

    def test_summary_exports_only_counters_from_both_expected_projects(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(
            MODULE, 'RESULT_DIRECTORIES', (Path(tmp) / 'unit', Path(tmp) / 'integration')
        ):
            for directory in MODULE.RESULT_DIRECTORIES:
                self.write_report(directory / 'identity_fixture.trx')
                (directory / 'unrelated.trx').write_text('invalid')
            (Path(tmp) / 'identity_fixture.trx').write_text('invalid')

            summary = MODULE.summarize()
            self.assertEqual(
                {
                    'reports': 2,
                    'total': 2,
                    'executed': 2,
                    'passed': 2,
                    'failed': 0,
                    'error': 0,
                    'timeout': 0,
                    'aborted': 0,
                    'notExecuted': 0,
                },
                summary,
            )

    def test_missing_unit_report_fails_closed(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(
            MODULE, 'RESULT_DIRECTORIES', (Path(tmp) / 'unit', Path(tmp) / 'integration')
        ):
            self.write_report(MODULE.RESULT_DIRECTORIES[1] / 'identity_fixture.trx')
            with self.assertRaisesRegex(SystemExit, '^Expected test report is missing.$'):
                MODULE.summarize()

    def test_missing_integration_report_fails_closed(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(
            MODULE, 'RESULT_DIRECTORIES', (Path(tmp) / 'unit', Path(tmp) / 'integration')
        ):
            self.write_report(MODULE.RESULT_DIRECTORIES[0] / 'identity_fixture.trx')
            with self.assertRaisesRegex(SystemExit, '^Expected test report is missing.$'):
                MODULE.summarize()

    def test_zero_reports_fail_closed(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(
            MODULE, 'RESULT_DIRECTORIES', (Path(tmp) / 'unit', Path(tmp) / 'integration')
        ):
            with self.assertRaisesRegex(SystemExit, '^Expected test report is missing.$'):
                MODULE.summarize()

    def test_zero_executed_tests_fail_closed(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(
            MODULE, 'RESULT_DIRECTORIES', (Path(tmp) / 'unit', Path(tmp) / 'integration')
        ):
            for directory in MODULE.RESULT_DIRECTORIES:
                self.write_report(directory / 'identity_fixture.trx', {
                    'total': 0,
                    'executed': 0,
                    'passed': 0,
                })
            with self.assertRaisesRegex(SystemExit, '^No tests were executed.$'):
                MODULE.summarize()

    def test_malformed_report_fails_without_disclosing_content(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(
            MODULE, 'RESULT_DIRECTORIES', (Path(tmp) / 'unit', Path(tmp) / 'integration')
        ):
            self.write_report(MODULE.RESULT_DIRECTORIES[0] / 'identity_fixture.trx')
            malformed = MODULE.RESULT_DIRECTORIES[1] / 'identity_fixture.trx'
            malformed.parent.mkdir(parents=True)
            malformed.write_text('<broken>private fixture text')
            with self.assertRaisesRegex(SystemExit, '^Could not safely summarize a test report.$'):
                MODULE.summarize()


if __name__ == '__main__':
    unittest.main()
