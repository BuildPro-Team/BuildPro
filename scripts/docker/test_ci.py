"""Unit tests for the live Docker showcase CI acceptance gates."""
import unittest

import ci


class ShowcaseCiAcceptanceTests(unittest.TestCase):
    FIRST_RUN = """PASS: guarded showcase identities (created 6, reused 0).
Showcase records (created / reused):
  materials: 12 / 0
  projects: 3 / 0
  tasks: 7 / 0
"""

    SECOND_RUN = """PASS: guarded showcase identities (created 0, reused 6).
Showcase records (created / reused):
  materials: 0 / 12
  projects: 0 / 3
  tasks: 0 / 7
"""

    def test_initial_run_requires_six_new_accounts_and_created_records(self):
        ci.verify_showcase_initial_seed(self.FIRST_RUN)

    def test_replay_requires_all_accounts_and_records_to_be_reused(self):
        ci.verify_showcase_replay(self.SECOND_RUN)

    def test_initial_run_rejects_missing_or_reused_showcase_accounts(self):
        output = self.FIRST_RUN.replace("created 6, reused 0", "created 5, reused 1")
        with self.assertRaisesRegex(ValueError, "exactly six"):
            ci.verify_showcase_initial_seed(output)

    def test_replay_rejects_identity_recreation(self):
        output = self.SECOND_RUN.replace("created 0, reused 6", "created 1, reused 5")
        with self.assertRaisesRegex(ValueError, "reuse all six"):
            ci.verify_showcase_replay(output)

    def test_replay_rejects_any_new_business_record(self):
        output = self.SECOND_RUN.replace("materials: 0 / 12", "materials: 1 / 11")
        with self.assertRaisesRegex(ValueError, "created records"):
            ci.verify_showcase_replay(output)

    def test_replay_rejects_missing_record_reuse_evidence(self):
        output = self.SECOND_RUN.replace("materials: 0 / 12", "materials: 0 / 0")
        output = output.replace("projects: 0 / 3", "projects: 0 / 0")
        output = output.replace("tasks: 0 / 7", "tasks: 0 / 0")
        with self.assertRaisesRegex(ValueError, "no record-reuse evidence"):
            ci.verify_showcase_replay(output)

    def test_initial_run_rejects_missing_record_summary(self):
        output = "PASS: guarded showcase identities (created 6, reused 0).\n"
        with self.assertRaisesRegex(ValueError, "no created-record evidence"):
            ci.verify_showcase_initial_seed(output)


if __name__ == "__main__":
    unittest.main()
