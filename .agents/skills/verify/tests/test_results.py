import importlib.util
import json
import xml.etree.ElementTree as ET
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[4]
FIXTURES = Path(__file__).parent / "fixtures"
SPEC = importlib.util.spec_from_file_location("verify_unity", ROOT / "tools/verify-unity.py")
HELPER = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(HELPER)


class TestResults(unittest.TestCase):
    def test_unity_cli_tokens_are_redacted_without_hiding_diagnostics(self):
        output = ('-accessToken temporary-secret\nerror CS0012: missing reference\n'
                  '-accessToken\nsecond-secret\n'
                  r'-accessToken\nthird-secret' + '\n'
                  '{"accessToken": "fourth-secret", "result": "failed"}\n'
                  '--accessToken "quoted secret"\n'
                  "--access-token='single-quoted-secret'")
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "stdout.txt"
            path.write_text(output)
            HELPER.redact_cli_output(path)
            redacted = path.read_text()
            for secret in ('temporary-secret', 'second-secret', 'third-secret', 'fourth-secret',
                           'quoted secret', 'single-quoted-secret'):
                self.assertNotIn(secret, redacted)
            self.assertIn('error CS0012: missing reference', redacted)
            self.assertIn('"result": "failed"', redacted)

    def test_pass_requires_successful_unity_exit(self):
        for exit_code, expected in ((0, "passed"), (1, "failed"), (124, "failed")):
            with self.subTest(exit_code=exit_code):
                report = HELPER.test_results(FIXTURES / "passed.xml", exit_code)
                self.assertEqual(expected, report["result"])
                self.assertEqual("Passed", report["rootResult"])
                self.assertEqual([], report["failedSuites"])
                self.assertEqual([{"name": "Playground.InputSmoke", "result": "Passed"}], report["cases"])

    def test_an_explicit_case_its_filter_left_out_never_ran_but_an_ignored_one_fails(self):
        report = HELPER.test_results(FIXTURES / "explicit-skipped.xml", 0)
        self.assertEqual(["Playground.InputSmoke", "Playground.Ignored"], [case["name"] for case in report["cases"]])
        self.assertEqual("failed", report["result"])

    def test_passing_cases_cannot_hide_suite_or_root_failure(self):
        for fixture, root_result in (("failed-teardown.xml", "Failed"),
                                     ("failed-suite.xml", "Passed"),
                                     ("failure-metadata.xml", "Passed")):
            with self.subTest(fixture=fixture):
                report = HELPER.test_results(FIXTURES / fixture, 0)
                self.assertEqual("failed", report["result"])
                self.assertEqual(root_result, report["rootResult"])
                self.assertEqual("Passed", report["cases"][0]["result"])
                self.assertTrue(report["failedSuites"])

    def test_failure_messages_survive_with_bounded_console_output(self):
        xml = ET.Element("test-run", result="Failed")
        suite = ET.SubElement(xml, "test-suite", fullname="Fixture", result="Failed")
        ET.SubElement(ET.SubElement(suite, "failure"), "message").text = "Teardown failed"
        message = "Expected clearance > 1, actual 0.2\n" + "x" * 3000
        for index in range(25):
            case = ET.SubElement(suite, "test-case", fullname=f"Case{index}", result="Failed")
            ET.SubElement(ET.SubElement(case, "failure"), "message").text = message
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "results.xml"
            ET.ElementTree(xml).write(path)
            report = HELPER.test_results(path, 0)
            self.assertEqual(message, report["cases"][0]["message"])
            self.assertEqual("Teardown failed", report["failedSuites"][1]["message"])
            summary = HELPER.result_summary(report)
            self.assertEqual(25, summary["failedCaseCount"])
            self.assertEqual(10, len(summary["failedCases"]))
            self.assertTrue(summary["failedCases"][0]["message"].startswith("Expected clearance"))
            self.assertLessEqual(len(summary["failedCases"][0]["message"]), 1000)
            self.assertIn("Teardown failed", json.dumps(summary))
            self.assertEqual(message, report["cases"][0]["message"])
            self.assertEqual(message, ET.parse(path).find(".//test-case/failure/message").text)

    def test_summary_preserves_xml_and_suite_failures(self):
        report = HELPER.test_results(FIXTURES / "failed-teardown.xml", 0)
        summary = HELPER.result_summary(report)
        self.assertEqual("failed", summary["result"])
        self.assertEqual(0, summary["failedCaseCount"])
        self.assertTrue(summary["failedSuites"])
        report["failedSuites"] *= 20
        self.assertLessEqual(len(HELPER.result_summary(report)["failedSuites"]), 5)
        with tempfile.TemporaryDirectory() as directory:
            report = HELPER.test_results(Path(directory) / "absent.xml", 0)
            self.assertIn("did not write", HELPER.result_summary(report)["xmlError"])

    def test_summary_bounds_selection_errors_and_prioritizes_suite_messages(self):
        report = HELPER.test_results(FIXTURES / "failed-teardown.xml", 0)
        report["selectionError"] = {"expected": ["x" * 2000] * 30, "actual": ["Other"] * 20}
        report["xmlError"] = "x" * 2000
        report["failedSuites"] = [{"result": "Failed"}] * 8 + [{"message": "Teardown assertion"}]
        summary = HELPER.result_summary(report)
        self.assertEqual(30, summary["selectionError"]["expectedCount"])
        self.assertEqual(20, summary["selectionError"]["actualCount"])
        self.assertEqual(10, len(summary["selectionError"]["expected"]))
        self.assertEqual(1000, len(summary["selectionError"]["expected"][0]))
        self.assertEqual(1000, len(summary["xmlError"]))
        self.assertEqual("Teardown assertion", summary["failedSuites"][0]["message"])
        self.assertEqual(30, len(report["selectionError"]["expected"]))

    def test_empty_run_fails(self):
        report = HELPER.test_results(FIXTURES / "empty.xml", 0)
        self.assertEqual("failed", report["result"])
        self.assertEqual([], report["cases"])
        self.assertIn("no selected test cases", report["xmlError"])

    def test_root_verdict_and_failure_metadata_cannot_be_omitted(self):
        passed = (FIXTURES / "passed.xml").read_text()
        variants = {
            "missing root verdict": passed.replace('result="Passed"', '', 1),
            "failed root only": passed.replace('result="Passed"', 'result="Failed"', 1),
            "root failure counter": passed.replace('failed="0"', 'failed="1"', 1),
            "suite failure element": passed.replace(
                '</test-suite>', '<failure><message>Teardown error</message></failure></test-suite>'),
            "failed case": passed.replace(
                'fullname="Playground.InputSmoke" result="Passed"',
                'fullname="Playground.InputSmoke" result="Failed"'),
        }
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "results.xml"
            for label, contents in variants.items():
                with self.subTest(label=label):
                    path.write_text(contents)
                    self.assertEqual("failed", HELPER.test_results(path, 0)["result"])

    def test_missing_and_malformed_xml_fail(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "results.xml"
            for contents in (None, "<test-run"):
                with self.subTest(contents=contents):
                    if contents is not None:
                        path.write_text(contents)
                    report = HELPER.test_results(path, 0)
                    self.assertEqual("failed", report["result"])
                    self.assertIsNone(report["rootResult"])
                    self.assertIn("xmlError", report)


if __name__ == "__main__":
    unittest.main()
