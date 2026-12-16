"""Isolated tests for the showcase seeder: an in-memory fake API, no Docker, network or database."""
from datetime import date
import json
from pathlib import Path
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock
import uuid

import showcase_seed as seed
from graduation_acceptance import AcceptanceFailure

SCOPE = {'project': 'buildpro-docker-000000000000', 'database': 'buildpro_test_docker_000000000000'}


class AtomicLedgerTests(unittest.TestCase):
    def test_transient_windows_sharing_error_retries_without_removing_previous_ledger(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'ledger.json'
            path.write_text('previous', encoding='utf-8')
            replace = seed.os.replace
            error = PermissionError('temporary sharing error')
            error.winerror = 32

            def busy_then_replace(source, destination):
                self.assertEqual(path.read_text(encoding='utf-8'), 'previous')
                if attempted.call_count == 1:
                    raise error
                replace(source, destination)

            with mock.patch.object(seed.os, 'replace', side_effect=busy_then_replace) as attempted:
                seed.atomic_write(path, 'next')

            self.assertEqual(attempted.call_count, 2)
            self.assertEqual(path.read_text(encoding='utf-8'), 'next')
            self.assertEqual(list(Path(directory).iterdir()), [path])


class Interrupted(AcceptanceFailure):
    pass


class FakeApi:
    """Synthetic responses for the seeder's recovery and ownership tests."""

    def __init__(self):
        self.tables = {'categories': {}, 'materials': {}, 'projects': {}, 'tasks': {}, 'requirements': {},
                       'requests': {}, 'conversations': {}}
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
        if head == 'projects' and route[2] == 'material-requests':
            if method == 'GET':
                return page([{**r, 'itemCount': len(r['items'])} for r in self.rows('requests', projectId=route[1])])
            return self.add('requests', {**body, 'projectId': route[1], 'requestedByUserId': user,
                              'status': 'DRAFT', 'items': []}, 'materialRequestId')
        if head == 'material-requests':
            request = self.tables['requests'].get(route[1])
            if request is None:
                return missing
            if method == 'GET':
                return request
            if route[2] == 'items':
                request['items'].append({**body, 'materialRequestItemId': str(uuid.uuid4())})
            elif route[2] == 'submit':
                request['status'] = 'PENDING_APPROVAL'
            elif route[2] == 'approve':
                request['status'] = 'APPROVED'
            else:
                raise AssertionError('Unexpected Material Request write')
            return request
        if head == 'conversations':
            if len(route) == 1 and method == 'GET':
                return page(list(self.tables['conversations'].values()))
            if len(route) == 1:
                return self.add('conversations', {'context': {'contextType': body['contextType'],
                                 'resourceId': body['resourceId']}, 'participants': [
                                     {'userId': participant} for participant in [user, *body['participantIds']]]},
                                'conversationId')
            row = self.tables['conversations'].get(route[1])
            if row is None:
                return missing
            if method == 'GET':
                return {'conversation': row, 'messages': []}
            return {}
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


class MaterialRequestRecoveryTests(SeederCase):
    def setUp(self):
        super().setUp()
        self.project_id = str(uuid.uuid4())
        self.material_id = str(uuid.uuid4())
        self.spec = ('TEST-MR', 'Test Project', None, 'siteEngineer', 3, [('Test material', '1', 'Sample')], 'DRAFT', '')
        patch = mock.patch.object(seed, 'REQUESTS', [self.spec])
        patch.start()
        self.addCleanup(patch.stop)
        self.key = f'request:{self.project_id}:TEST-MR'

    def seeder(self):
        seeder = super().seeder()
        seeder.projects['Test Project'] = self.project_id
        seeder.materials['Test material'] = self.material_id
        return seeder

    def add_draft(self, *, items=None, project_id=None):
        return self.api.add('requests', {'projectId': project_id or self.project_id, 'requestedByUserId': 'siteEngineer',
                            'status': 'DRAFT', 'items': items or []}, 'materialRequestId')

    def test_intent_write_failure_prevents_header_creation(self):
        seeder = self.seeder()
        with mock.patch.object(seed, 'atomic_write', side_effect=OSError):
            with self.assertRaises(OSError):
                seeder.material_requests()
        self.assertEqual(0, self.api.posts)
        self.assertEqual(set(), self.seeder().ledger.pending_requests)
        self.seeder().material_requests()
        self.assertEqual(1, len(self.api.tables['requests']))

    def assert_header_is_not_replayed(self, when, expected_drafts):
        self.api.interrupt = (1, when)
        with self.assertRaises(Interrupted):
            self.seeder().material_requests()
        self.api.interrupt = None
        seeder = self.seeder()
        self.assertEqual({self.key}, seeder.ledger.pending_requests)
        with self.assertRaisesRegex(seed.SeedConflict, 'unresolved header creation'):
            seeder.material_requests()
        self.assertEqual(1, self.api.posts)
        self.assertEqual(expected_drafts, len(self.api.tables['requests']))

    def test_interruption_before_header_commit_leaves_unknown_outcome(self):
        self.assert_header_is_not_replayed('before', 0)

    def test_interruption_after_header_commit_never_duplicates_the_draft(self):
        self.assert_header_is_not_replayed('after', 1)

    def test_failure_after_header_response_before_id_is_saved_blocks_replay(self):
        seeder = self.seeder()
        with mock.patch.object(seeder.ledger, 'put', side_effect=OSError):
            with self.assertRaises(OSError):
                seeder.material_requests()
        with self.assertRaisesRegex(seed.SeedConflict, 'unresolved header creation'):
            self.seeder().material_requests()
        self.assertEqual(1, self.api.posts)
        self.assertEqual(1, len(self.api.tables['requests']))

    def test_item_interruptions_resume_the_recorded_header(self):
        self.api.interrupt = (2, 'before')
        with self.assertRaises(Interrupted):
            self.seeder().material_requests()
        recorded = self.seeder().ledger.get(self.key)['id']
        self.api.interrupt = (3, 'after')
        with self.assertRaises(Interrupted):
            self.seeder().material_requests()
        self.api.interrupt = None
        self.seeder().material_requests()
        self.assertEqual(3, self.api.posts)
        self.assertEqual([recorded], list(self.api.tables['requests']))
        self.assertEqual(1, len(self.api.tables['requests'][recorded]['items']))

    def test_unmarked_legacy_draft_blocks_creation_without_adoption(self):
        self.add_draft()
        with self.assertRaisesRegex(seed.SeedConflict, 'unmarked draft'):
            self.seeder().material_requests()
        self.assertEqual(0, self.api.posts)
        self.assertIsNone(self.seeder().ledger.get(self.key))

    def test_only_the_project_scoped_exact_item_marker_can_recover_without_an_id(self):
        marked_item = {'materialId': self.material_id, 'requestedQuantity': '1',
                       'specification': 'TEST-MR: Sample', 'materialRequestItemId': str(uuid.uuid4())}
        self.add_draft(items=[marked_item], project_id=str(uuid.uuid4()))
        self.add_draft(items=[{**marked_item, 'specification': 'TEST-MR: unrelated'}])
        marked = self.add_draft(items=[marked_item])
        self.seeder().material_requests()
        self.assertEqual(marked['materialRequestId'], self.seeder().ledger.get(self.key)['id'])
        self.assertEqual(0, self.api.posts)

    def test_version_one_recorded_header_is_reused_and_migrated(self):
        prior = self.add_draft()
        (self.private / seed.STATE_FILE).write_text(json.dumps({
            'version': 1, 'scope': SCOPE, 'records': {'request:TEST-MR': {'id': prior['materialRequestId'], 'created': True}},
        }), encoding='utf-8')
        self.seeder().material_requests()
        self.assertEqual(prior['materialRequestId'], self.seeder().ledger.get(self.key)['id'])
        self.assertEqual(1, self.api.posts)

    def test_lost_submit_and_approval_responses_reuse_recorded_lifecycle_state(self):
        approved = (*self.spec[:6], 'APPROVED', 'Reviewed')
        with mock.patch.object(seed, 'REQUESTS', [approved]):
            for write in (3, 4):
                self.api.interrupt = (write, 'after')
                with self.assertRaises(Interrupted):
                    self.seeder().material_requests()
            self.api.interrupt = None
            self.seeder().material_requests()
        self.assertEqual(4, self.api.posts)
        self.assertEqual(1, len(self.api.tables['requests']))
        self.assertEqual('APPROVED', next(iter(self.api.tables['requests'].values()))['status'])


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


class ConversationRecoveryTests(SeederCase):
    def setUp(self):
        super().setUp()
        self.project_id = str(uuid.uuid4())
        self.context = {'contextType': 'PROJECT', 'resourceId': self.project_id}
        patch = mock.patch.object(seed, 'CONVERSATIONS',
                                  [('test', 'manager', 'PROJECT', ('project', 'Test Project'), ['siteEngineer'], [])])
        patch.start()
        self.addCleanup(patch.stop)

    def seeder(self):
        seeder = super().seeder()
        seeder.projects['Test Project'] = self.project_id
        return seeder

    def add_conversation(self, *members):
        return self.api.add('conversations', {'context': self.context, 'participants': [{'userId': p} for p in members]},
                            'conversationId')['conversationId']

    def test_adopts_the_exact_participant_set_even_with_other_threads_in_context(self):
        self.add_conversation('manager', 'siteEngineer', 'outside')
        exact = self.add_conversation('siteEngineer', 'manager')
        self.seeder().conversations()
        self.assertEqual(exact, self.seeder().ledger.get('conversation:test')['id'])
        self.assertEqual(0, self.api.posts)

    def test_refuses_recorded_thread_if_it_has_an_extra_participant(self):
        seeder = self.seeder()
        seeder.ledger.put('conversation:test', self.add_conversation('manager', 'siteEngineer', 'outside'), True)
        with self.assertRaisesRegex(seed.SeedConflict, 'participants'):
            seeder.conversations()
        self.assertEqual(0, self.api.posts)

    def test_lost_create_response_recovers_the_exact_thread(self):
        self.api.interrupt = (1, 'after')
        with self.assertRaises(Interrupted):
            self.seeder().conversations()
        self.api.interrupt = None
        self.seeder().conversations()
        self.assertEqual(1, self.api.posts)
        self.assertEqual(1, len(self.api.tables['conversations']))


class NotificationScopeTests(SeederCase):
    def test_run_leaves_read_state_unchanged_even_for_a_seeded_destination(self):
        owned = str(uuid.uuid4())
        for resource in (owned, owned, str(uuid.uuid4())):
            self.api.notifications.append({'notificationId': str(uuid.uuid4()), 'recipient': 'manager',
                                           'resource': resource, 'isRead': False})
        seeder = self.seeder()
        seeder.ledger.put('request:example', owned, True)
        steps = ('catalog', 'suppliers', 'projects_and_members', 'tasks_and_requirements', 'material_requests',
                 'rfqs_and_quotes', 'purchase_orders', 'deliveries_and_receipts', 'task_statuses', 'conversations',
                 'complete_project')
        with mock.patch.multiple(seeder, **{name: mock.Mock(__name__=name) for name in steps}):
            seeder.run(report=mock.Mock())
        self.assertEqual([], self.api.marked)
        self.assertTrue(all(not row['isRead'] for row in self.api.notifications))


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
    valid_user = {'id': str(uuid.uuid4()), 'fullName': 'Fictional Engineer',
                  'organizationId': str(uuid.uuid4()), 'roles': ['SITE_ENGINEER']}

    def make_factory(self, me=None, fail_in_init=False):
        events = []
        current = {'user': dict(self.valid_user)} if me is None else me
        initial_id = self.valid_user['id']

        class Login:
            def __init__(self, identity, role):
                self.secret = 'opaque'
                self.user_id = initial_id
                events.append('login')
                if fail_in_init:
                    raise AcceptanceFailure('Unexpected role for a synthetic account.')

            def get(self, path):
                return current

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
        factory, events = self.make_factory(me={'user': {**self.valid_user, 'id': str(uuid.uuid4())}})
        with self.assertRaisesRegex(seed.SeedConflict, 'different authenticated user'):
            seed.open_session(self.identity, 'SITE_ENGINEER', factory)
        self.assertEqual(['login', 'logout'], events)

    def test_accepts_the_public_contract_without_email_or_account_status(self):
        factory, events = self.make_factory()
        session = seed.open_session(self.identity, 'SITE_ENGINEER', factory)
        self.assertEqual(self.valid_user['organizationId'], session.organization_id)
        self.assertEqual(['login'], events)

    def test_missing_invalid_or_incompatible_claims_are_rejected_and_revoked(self):
        for response in ({}, {'user': []}, {'user': {**self.valid_user, 'fullName': ''}},
                         {'user': {**self.valid_user, 'organizationId': None}},
                         {'user': {**self.valid_user, 'id': 'invalid'}},
                         {'user': {**self.valid_user, 'roles': ['SITE_ENGINEER', 'MANAGER']}}):
            with self.subTest(response=response):
                factory, events = self.make_factory(me=response)
                with self.assertRaises(seed.SeedConflict):
                    seed.open_session(self.identity, 'SITE_ENGINEER', factory)
                self.assertEqual(['login', 'logout'], events)

    def test_incompatible_buyer_supplier_and_duplicate_user_groups_are_rejected(self):
        def group():
            return {'manager': SimpleNamespace(organization_id='buyer', user_id='manager'),
                    'siteEngineer': SimpleNamespace(organization_id='buyer', user_id='engineer'),
                    'supplier': SimpleNamespace(organization_id='supplier', user_id='supplier')}

        seed.validate_session_group(group())
        for key, field, value in (('siteEngineer', 'organization_id', 'other'),
                                  ('supplier', 'organization_id', 'buyer'),
                                  ('supplier', 'user_id', 'manager')):
            with self.subTest(key=key, field=field):
                sessions = group()
                setattr(sessions[key], field, value)
                with self.assertRaises(seed.SeedConflict):
                    seed.validate_session_group(sessions)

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
