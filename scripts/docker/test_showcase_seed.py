"""Isolated tests for the showcase seeder: an in-memory fake API, no Docker, network or database."""
from datetime import date
import json
from pathlib import Path
import tempfile
import unittest
from unittest import mock
import uuid

import showcase_seed as seed
from graduation_acceptance import AcceptanceFailure

SCOPE = {'project': 'buildpro-docker-000000000000', 'database': 'buildpro_test_docker_000000000000'}


class Interrupted(AcceptanceFailure):
    pass


class FakeApi:
    """Just enough of /api/v1 for catalog, Project, Task and notification steps."""

    def __init__(self):
        self.tables = {'categories': {}, 'materials': {}, 'projects': {}, 'tasks': {}, 'requirements': {}}
        self.members = {}
        self.posts = 0
        self.interrupt = None  # (post number, 'before' | 'after')
        self.notifications = []
        self.marked = []

    def add(self, table, row, field):
        row = dict(row, **{field: str(uuid.uuid4())})
        self.tables[table][row[field]] = row
        return row

    def rows(self, table, **where):
        return [r for r in self.tables[table].values() if all(r.get(k) == v for k, v in where.items())]

    def handle(self, user, method, path, body):
        route = path.split('?')[0].strip('/').split('/')
        query = dict(p.split('=') for p in path.split('?')[1].split('&')) if '?' in path else {}
        page = lambda rows: {'data': rows, 'page': {'totalPages': 1}}
        missing = {'code': 'NOT_FOUND'}
        if method == 'POST':
            self.posts += 1
            if self.interrupt and self.interrupt[0] == self.posts and self.interrupt[1] == 'before':
                raise Interrupted('simulated interruption before the write')
        result = self._route(user, method, route, query, body, page, missing)
        if method == 'POST' and self.interrupt and self.interrupt[0] == self.posts and self.interrupt[1] == 'after':
            raise Interrupted('simulated interruption after the write')
        return result

    def _route(self, user, method, route, query, body, page, missing):
        tables = {'material-categories': ('categories', 'materialCategoryId'), 'materials': ('materials', 'materialId'),
                  'projects': ('projects', 'projectId'), 'tasks': ('tasks', 'taskId')}
        head = route[0]
        if head in tables and len(route) == 1:
            table, field = tables[head]
            if method == 'GET':
                return page(list(self.tables[table].values()))
            extra = {'status': 'ACTIVE'} if head == 'projects' else {}
            return self.add(table, {**body, **extra}, field)
        if head in tables and len(route) == 2:
            return self.tables[tables[head][0]].get(route[1], missing)
        if head == 'projects' and route[2] == 'members':
            current = self.members.setdefault(route[1], set())
            if method == 'GET':
                return page([{'userId': u} for u in sorted(current)])
            current.add(body['userId'])
            return {}
        if head == 'projects' and route[2] == 'tasks':
            if method == 'GET':
                return page(self.rows('tasks', projectId=route[1]))
            return self.add('tasks', {'projectId': route[1], 'title': body['title'], 'status': 'NOT_STARTED',
                                      'assignedToUserId': body.get('assignedToUserId')}, 'taskId')
        if head == 'tasks' and route[2] == 'material-requirements':
            if method == 'GET':
                return page(self.rows('requirements', taskId=route[1]))
            return self.add('requirements', {'taskId': route[1], 'materialId': body['materialId'],
                                             'requiredQuantity': body['requiredQuantity']}, 'taskMaterialRequirementId')
        if head == 'notifications' and len(route) == 1:
            return {'data': [n for n in self.notifications if n['recipient'] == user and not n['isRead']], 'nextCursor': None}
        if head == 'notifications' and route[2] == 'destination':
            note = next(n for n in self.notifications if n['notificationId'] == route[1])
            return {'resourceType': 'X', 'resourceId': note['resource']}
        if head == 'notifications' and route[2] == 'mark-read':
            note = next(n for n in self.notifications if n['notificationId'] == route[1])
            note['isRead'] = True
            self.marked.append(note['notificationId'])
            return None
        raise AssertionError('Unhandled fake route ' + '/'.join(route))


class FakeSession:
    def __init__(self, api, name):
        self.api, self.user_id, self.logged_out = api, name, False

    def call(self, method, path, *, body=None, tag=None, expected=200, code=None):
        return self.api.handle(self.user_id, method, path, body), {}

    def get(self, path, **options):
        return self.call('GET', path, **options)[0]

    def version(self, method, path, **options):
        return self.call(method, path, **options)[0], '"tag"'

    def logout(self):
        self.logged_out = True


class SeederCase(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.private = Path(self.folder.name)
        self.api = FakeApi()
        self.sessions = {key: FakeSession(self.api, key) for key in seed.ROLES}

    def tearDown(self):
        self.folder.cleanup()

    def seeder(self):
        return seed.Seeder(self.sessions, date(2026, 12, 8), seed.Ledger(self.private / seed.STATE_FILE, SCOPE))

    def catalog_and_tasks(self):
        seeder = self.seeder()
        seeder.catalog()
        seeder.projects_and_members()
        seeder.tasks_and_requirements()
        return seeder

    def counts(self):
        return {table: len(rows) for table, rows in self.api.tables.items()}


class RepeatedRunTests(SeederCase):
    def test_second_run_creates_nothing_and_reuses_every_record(self):
        self.catalog_and_tasks()
        first = self.counts()
        second = self.catalog_and_tasks()
        self.assertEqual(first, self.counts())
        self.assertTrue(all(created == 0 for created, _ in second.counts.values()), second.counts)
        self.assertEqual(len(seed.TASKS), len(self.api.tables['tasks']))

    def test_existing_unrecorded_records_are_adopted_not_duplicated(self):
        category = self.api.add('categories', {'name': 'Masonry'}, 'materialCategoryId')
        self.api.add('materials', {'name': seed.BLOCK, 'defaultUnit': 'piece',
                                   'materialCategoryId': category['materialCategoryId']}, 'materialId')
        self.catalog_and_tasks()
        self.assertEqual(1, len(self.api.rows('categories', name='Masonry')))
        self.assertEqual(1, len(self.api.rows('materials', name=seed.BLOCK)))


class PartialFailureTests(SeederCase):
    def assert_recovers(self, when):
        self.api.interrupt = (7, when)
        with self.assertRaises(Interrupted):
            self.catalog_and_tasks()
        self.api.interrupt = None
        self.catalog_and_tasks()
        names = [r['name'] for r in self.api.tables['materials'].values()]
        self.assertEqual(sorted(set(names)), sorted(names), 'duplicate materials after recovery')
        self.assertEqual(sum(len(e) for e in seed.CATALOG.values()), len(names))
        self.assertEqual(len(seed.TASKS), len(self.api.tables['tasks']))

    def test_interruption_before_a_write_resumes_without_duplicates(self):
        self.assert_recovers('before')

    def test_interruption_after_server_write_but_before_ledger_write_resumes_without_duplicates(self):
        self.assert_recovers('after')

    def test_ledger_survives_a_crashed_run_with_ids_recorded_so_far(self):
        self.api.interrupt = (3, 'before')
        with self.assertRaises(Interrupted):
            self.seeder().catalog()
        ledger = json.loads((self.private / seed.STATE_FILE).read_text())
        self.assertEqual(2, len(ledger['records']))


class CollisionTests(SeederCase):
    def test_duplicate_named_category_is_rejected_as_ambiguous(self):
        for _ in range(2):
            self.api.add('categories', {'name': 'Masonry'}, 'materialCategoryId')
        with self.assertRaisesRegex(seed.SeedConflict, 'ambiguous'):
            self.seeder().catalog()

    def test_material_with_a_different_unit_is_rejected_as_incompatible(self):
        category = self.api.add('categories', {'name': 'Masonry'}, 'materialCategoryId')
        self.api.add('materials', {'name': seed.BLOCK, 'defaultUnit': 'pallet',
                                   'materialCategoryId': category['materialCategoryId']}, 'materialId')
        with self.assertRaisesRegex(seed.SeedConflict, 'incompatible \\(unit\\)'):
            self.seeder().catalog()

    def test_task_with_same_title_in_same_project_twice_is_ambiguous(self):
        seeder = self.seeder()
        seeder.catalog()
        seeder.projects_and_members()
        project_id = seeder.projects[seed.NCT]
        for _ in range(2):
            self.api.add('tasks', {'projectId': project_id, 'title': 'Pour Level 3 Slab', 'status': 'NOT_STARTED',
                                   'assignedToUserId': 'siteEngineer'}, 'taskId')
        with self.assertRaisesRegex(seed.SeedConflict, 'ambiguous'):
            seeder.tasks_and_requirements()

    def test_same_task_title_in_another_project_is_not_matched(self):
        seeder = self.seeder()
        seeder.catalog()
        seeder.projects_and_members()
        self.api.add('tasks', {'projectId': seeder.projects[seed.RRB], 'title': 'Pour Level 3 Slab',
                               'status': 'COMPLETED', 'assignedToUserId': None}, 'taskId')
        seeder.tasks_and_requirements()
        self.assertEqual(1, len(self.api.rows('tasks', projectId=seeder.projects[seed.NCT], title='Pour Level 3 Slab')))

    def test_task_beyond_its_showcase_state_is_rejected(self):
        seeder = self.seeder()
        seeder.catalog()
        seeder.projects_and_members()
        self.api.add('tasks', {'projectId': seeder.projects[seed.NCT], 'title': 'Pour Level 3 Slab',
                               'status': 'COMPLETED', 'assignedToUserId': 'siteEngineer'}, 'taskId')
        with self.assertRaisesRegex(seed.SeedConflict, 'incompatible \\(status\\)'):
            seeder.tasks_and_requirements()

    def test_recorded_record_that_disappeared_is_rejected(self):
        self.seeder().catalog()
        self.api.tables['categories'].clear()
        with self.assertRaisesRegex(seed.SeedConflict, 'no longer exists'):
            self.seeder().catalog()

    def test_state_file_from_another_stack_is_rejected(self):
        self.seeder().catalog()
        with self.assertRaisesRegex(seed.SeedConflict, 'another stack'):
            seed.Ledger(self.private / seed.STATE_FILE, {**SCOPE, 'database': 'buildpro_test_docker_ffffffffffff'})


class NotificationScopeTests(SeederCase):
    def test_only_seeder_finished_resources_are_marked_read(self):
        owned, foreign = str(uuid.uuid4()), str(uuid.uuid4())
        for resource in (owned, foreign):
            self.api.notifications.append({'notificationId': str(uuid.uuid4()), 'recipient': 'manager',
                                           'resource': resource, 'isRead': False, 'createdAt': '2026-12-08T00:00:00Z'})
        seeder = self.seeder()
        seeder.acknowledged = {owned}
        seeder.notifications()
        self.assertEqual([self.api.notifications[0]['notificationId']], self.api.marked)
        self.assertFalse(self.api.notifications[1]['isRead'])

    def test_nothing_is_marked_when_the_seeder_created_nothing(self):
        self.api.notifications.append({'notificationId': 'n1', 'recipient': 'manager', 'resource': 'r',
                                       'isRead': False, 'createdAt': '2026-12-08T00:00:00Z'})
        self.seeder().notifications()
        self.assertEqual([], self.api.marked)


class ConcurrencyTests(unittest.TestCase):
    def test_second_concurrent_run_is_refused_and_lock_is_released_afterwards(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / seed.LOCK_FILE
            with seed.RunLock(path):
                with self.assertRaisesRegex(seed.SeedConflict, 'in progress'):
                    with seed.RunLock(path):
                        pass
            with seed.RunLock(path):
                pass


class AtomicWriteTests(unittest.TestCase):
    def test_replace_failure_keeps_original_and_leaves_no_temp_file(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'fixture.json'
            path.write_text('original', encoding='utf-8')
            with mock.patch.object(seed.os, 'replace', side_effect=OSError('disk full')):
                with self.assertRaises(OSError):
                    seed.atomic_write(path, 'new')
            self.assertEqual('original', path.read_text(encoding='utf-8'))
            self.assertEqual(['fixture.json'], [p.name for p in Path(folder).iterdir()])

    def test_successful_write_replaces_content(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'fixture.json'
            seed.atomic_write(path, 'one')
            seed.atomic_write(path, 'two')
            self.assertEqual('two', path.read_text(encoding='utf-8'))
            self.assertEqual(1, len(list(Path(folder).iterdir())))


class IdentityFixtureTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.private = Path(self.folder.name)
        self.path = self.private / 'demo-identity.json'

    def tearDown(self):
        self.folder.cleanup()

    def write(self, fixture):
        self.path.write_text(json.dumps(fixture), encoding='utf-8')

    def test_missing_accounts_are_added_and_existing_secrets_are_never_rotated(self):
        keep = 'k' * 43
        self.write({'graduationAccounts': {}, 'showcaseAccounts': {
            'siteEngineerLina': {'email': 'lina.haddad@buildpro.test', 'password': keep}}})
        fixture = seed.ensure_private_accounts(self.private)
        self.assertEqual(keep, fixture['showcaseAccounts']['siteEngineerLina']['password'])
        self.assertEqual(set(seed.SHOWCASE_ACCOUNTS), set(fixture['showcaseAccounts']))
        self.assertEqual(fixture, json.loads(self.path.read_text(encoding='utf-8')))
        before = self.path.read_text(encoding='utf-8')
        seed.ensure_private_accounts(self.private)
        self.assertEqual(before, self.path.read_text(encoding='utf-8'))

    def test_unexpected_email_is_rejected_without_writing(self):
        self.write({'showcaseAccounts': {'siteEngineerLina': {'email': 'someone@buildpro.test', 'password': 'k' * 43}}})
        before = self.path.read_text(encoding='utf-8')
        with self.assertRaises(seed.SeedConflict):
            seed.ensure_private_accounts(self.private)
        self.assertEqual(before, self.path.read_text(encoding='utf-8'))

    def test_weak_password_and_unknown_entries_are_rejected(self):
        self.write({'showcaseAccounts': {'siteEngineerLina': {'email': 'lina.haddad@buildpro.test', 'password': 'short'}}})
        with self.assertRaises(seed.SeedConflict):
            seed.ensure_private_accounts(self.private)
        self.write({'showcaseAccounts': {'intruder': {'email': 'x@buildpro.test', 'password': 'k' * 43}}})
        with self.assertRaises(seed.SeedConflict):
            seed.ensure_private_accounts(self.private)


class SessionCleanupTests(unittest.TestCase):
    def make_factory(self, me=None, fail_in_init=False):
        events = []

        class Login:
            def __init__(self, identity, role):
                self.secret = 'opaque'
                events.append('login')
                if fail_in_init:
                    raise AcceptanceFailure('Unexpected role for a synthetic account.')

            def get(self, path):
                return {'user': me or {'email': 'lina.haddad@buildpro.test', 'status': 'ACTIVE'}}

            def logout(self):
                events.append('logout')
        return Login, events

    identity = {'email': 'lina.haddad@buildpro.test', 'password': 'k' * 43}

    def test_failed_validation_after_login_revokes_the_session(self):
        factory, events = self.make_factory(fail_in_init=True)
        with self.assertRaises(AcceptanceFailure):
            seed.open_session(self.identity, 'SITE_ENGINEER', factory)
        self.assertEqual(['login', 'logout'], events)

    def test_login_resolving_to_another_account_is_rejected_and_revoked(self):
        factory, events = self.make_factory(me={'email': 'other@buildpro.test', 'status': 'ACTIVE'})
        with self.assertRaisesRegex(seed.SeedConflict, 'different account'):
            seed.open_session(self.identity, 'SITE_ENGINEER', factory)
        self.assertEqual(['login', 'logout'], events)

    def test_inactive_account_is_rejected_and_revoked(self):
        factory, events = self.make_factory(me={'email': 'lina.haddad@buildpro.test', 'status': 'SUSPENDED'})
        with self.assertRaisesRegex(seed.SeedConflict, 'not active'):
            seed.open_session(self.identity, 'SITE_ENGINEER', factory)
        self.assertEqual(['login', 'logout'], events)

    def test_close_sessions_revokes_all_even_when_one_fails(self):
        class Good:
            revoked = False

            def logout(self):
                Good.revoked = True

        class Broken:
            def logout(self):
                raise AcceptanceFailure('network')
        sessions = {'a': Broken(), 'b': Good()}
        self.assertEqual(1, seed.close_sessions(sessions))
        self.assertTrue(Good.revoked)
        self.assertEqual({}, sessions)


if __name__ == '__main__':
    unittest.main()
