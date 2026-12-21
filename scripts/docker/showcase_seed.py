"""Idempotently populate the owned local Docker stack with a connected BuildPro showcase scenario.

Development/demo only. Every write goes through the real /api/v1 endpoints as the role that owns the
action, so lifecycle rules, authorization and generated notifications stay authentic. The only direct
database step is the guarded ContainerTools `seed-showcase-identities` operation, which adds fictional
accounts that the API cannot provision. Re-running reuses existing records by natural key and only
advances workflows that are behind; it never deletes, resets or rewrites existing data.

Safety: a run-wide OS lock prevents concurrent runs; every record is resolved by a deterministic key
recorded in a private, stack-scoped ledger (.buildpro/docker/showcase-state.json) or by a scoped natural
key. Ambiguous or incompatible records stop the run. Material Request creates use a durable intent to
block replay when the API cannot identify an unmarked header. Notification read state is preserved.

Usage (after `python scripts/docker/stack.py up` and `seed-graduation`):
    python scripts/docker/showcase_seed.py

Never prints passwords, session values, response bodies or connection values.
"""
from datetime import datetime, timedelta, timezone
from decimal import Decimal
import json
import os
import re
import secrets
import subprocess
import sys
import time
import uuid

import stack
from graduation_acceptance import AcceptanceFailure, Session, require, supplier_profile

NAMESPACE = uuid.UUID('6f1d3c52-2b8e-4f43-9a4e-5b0c6d7e8f90')
SHOWCASE_ACCOUNTS = {
    'siteEngineerLina': 'lina.haddad@buildpro.test',
    'siteEngineerOmar': 'omar.nassar@buildpro.test',
    'procurementOfficerRana': 'rana.khalil@buildpro.test',
    'supplierCrestline': 'sami.odeh@buildpro.test',
    'supplierMeridian': 'dana.saleh@buildpro.test',
    'supplierHarborview': 'karim.aziz@buildpro.test',
}

RMC, CEMENT, SAND = 'Ready-Mix Concrete C30/37', 'Portland Cement CEM I 42.5N', 'Washed Sharp Sand'
REBAR12, REBAR16, MESH, TIE = 'Rebar B500B 12 mm', 'Rebar B500B 16 mm', 'Welded Mesh A193', 'Annealed Tie Wire 1.6 mm'
BLOCK, MORTAR = 'Hollow Concrete Block 200 mm', 'Masonry Mortar M5'
CABLE, CONDUIT, BOARD = 'XLPE Power Cable 4x16 mm2', 'PVC Conduit 25 mm', 'Distribution Board 24-Way'
PPR, DRAIN = 'PPR Pipe PN20 32 mm', 'uPVC Drain Pipe 110 mm'

CATALOG = {
    'Concrete & Cement': [
        (RMC, 'm3', 'EN 206 C30/37, S3 slump, 20 mm maximum aggregate'),
        (CEMENT, 'bag', '50 kg bag, EN 197-1'),
        (SAND, 'ton', 'Washed concreting sand, 0-4 mm'),
    ],
    'Reinforcement Steel': [
        (REBAR12, 'ton', 'Ribbed bar to BS 4449, 12 m stock lengths'),
        (REBAR16, 'ton', 'Ribbed bar to BS 4449, 12 m stock lengths'),
        (MESH, 'sheet', '4.8 x 2.4 m sheet, 7 mm bars at 200 mm centres'),
        (TIE, 'kg', 'Black annealed wire in 25 kg coils'),
    ],
    'Masonry': [
        (BLOCK, 'piece', '400 x 200 x 200 mm hollow block, 7 N/mm2'),
        (MORTAR, 'bag', '25 kg premixed masonry mortar'),
    ],
    'Electrical': [
        (CABLE, 'm', 'Cu/XLPE/PVC 0.6/1 kV armoured power cable'),
        (CONDUIT, 'm', 'Heavy-gauge rigid PVC conduit, 3 m lengths'),
        (BOARD, 'piece', 'Three-phase IP41 board with main isolator'),
    ],
    'Plumbing & Drainage': [
        (PPR, 'm', 'PN20 hot and cold water pipe, 4 m lengths'),
        (DRAIN, 'm', 'EN 1401 SN4 drain pipe, 6 m lengths'),
    ],
}

SUPPLIERS = {
    'supplier': ('Graduation Supply', [
        (CEMENT, 'GS-CEM-425', 'AVAILABLE', 'Palletised 50 kg bags, next-day delivery'),
        (SAND, 'GS-SND-04', 'AVAILABLE', 'Tipper delivery in 20 t loads'),
        (RMC, 'GS-RMC-C30', 'AVAILABLE', 'Batched at the Northfield plant'),
        (BLOCK, 'GS-BLK-200', 'AVAILABLE', 'Shrink-wrapped pallets of 72 blocks'),
        (MORTAR, 'GS-MOR-M5', 'AVAILABLE', 'Premixed 25 kg bags'),
        (REBAR12, 'GS-RB-12', 'UNAVAILABLE', 'Out of stock until the next mill allocation'),
    ]),
    'supplierCrestline': ('Crestline Building Materials', [
        (RMC, 'CBM-RMC-3037', 'AVAILABLE', 'Pump or skip placement, Eastside batching plant'),
        (CEMENT, 'CBM-CEM-42N', 'AVAILABLE', 'Bagged cement, 64 bags per pallet'),
        (SAND, 'CBM-SAND-W', 'AVAILABLE', 'Washed sand, bulk or 1 t bags'),
        (BLOCK, 'CBM-HCB-20', 'AVAILABLE', 'Hollow blocks, crane-offload pallets'),
        (MORTAR, 'CBM-M5-25', 'AVAILABLE', 'Premixed M5 mortar'),
        (PPR, 'CBM-PPR-32', 'AVAILABLE', 'PN20 PPR pipe and fittings'),
        (DRAIN, 'CBM-UPVC-110', 'AVAILABLE', 'SN4 drainage pipe'),
    ]),
    'supplierMeridian': ('Meridian Steel & Rebar', [
        (REBAR12, 'MSR-B500-12', 'AVAILABLE', 'Cut and bent to schedule on request'),
        (REBAR16, 'MSR-B500-16', 'AVAILABLE', 'Cut and bent to schedule on request'),
        (MESH, 'MSR-A193', 'AVAILABLE', 'Standard A193 sheets'),
        (TIE, 'MSR-TW-16', 'AVAILABLE', '25 kg coils'),
    ]),
    'supplierHarborview': ('Harborview Electrical Supply', [
        (CABLE, 'HES-XLPE-416', 'AVAILABLE', 'Cut to length from 500 m drums'),
        (CONDUIT, 'HES-PVC-25', 'AVAILABLE', 'Bundles of 30 lengths'),
        (BOARD, 'HES-DB24-3P', 'AVAILABLE', 'Factory-assembled, 10-day lead time'),
    ]),
}

NCT, RRB = 'Northgate Commercial Tower', 'Riverside Residential Block B'
ELW, HPC = 'Eastgate Logistics Warehouse', 'Harbor Point Clinic Fit-Out'
PROJECTS = {
    NCT: ['procurementOfficer', 'siteEngineer', 'siteEngineerLina', 'procurementOfficerRana'],
    RRB: ['procurementOfficer', 'siteEngineer', 'siteEngineerOmar', 'procurementOfficerRana'],
    ELW: ['procurementOfficer', 'siteEngineerLina', 'procurementOfficerRana'],
    HPC: ['procurementOfficer', 'siteEngineerOmar'],
}

# (project, title, assignee, due offset days, final status, requirements)
TASKS = [
    (NCT, 'Erect Level 2 Column Formwork', 'siteEngineer', -12, 'COMPLETED', []),
    (NCT, 'Pour Level 3 Slab', 'siteEngineer', 9, 'IN_PROGRESS', [(RMC, '85'), (REBAR12, '4.2'), (MESH, '60')]),
    (NCT, 'Install Ground-Floor Electrical Rough-In', 'siteEngineerLina', 24, 'NOT_STARTED',
     [(CABLE, '650'), (CONDUIT, '900'), (BOARD, '3')]),
    (NCT, 'Basement Waterproofing Inspection', 'siteEngineerLina', -3, 'IN_PROGRESS', [(SAND, '12')]),
    (NCT, 'Level 4 Blockwork Setting-Out', 'siteEngineer', 30, 'NOT_STARTED', [(BLOCK, '2000'), (MORTAR, '70')]),
    (RRB, 'Excavate and Pour Strip Foundations', 'siteEngineerOmar', -6, 'COMPLETED', [(RMC, '42'), (REBAR16, '2.8')]),
    (RRB, 'Build Ground-Floor Blockwork', 'siteEngineerOmar', 15, 'IN_PROGRESS', [(BLOCK, '4800'), (MORTAR, '160')]),
    (RRB, 'First-Fix Plumbing', 'siteEngineer', 32, 'NOT_STARTED', [(PPR, '320'), (DRAIN, '140')]),
    (ELW, 'Site Clearance and Topographic Survey', 'siteEngineerLina', 6, 'NOT_STARTED', []),
    (ELW, 'Prepare Pad Footing Reinforcement', 'siteEngineerLina', 20, 'NOT_STARTED', [(REBAR16, '6'), (TIE, '120')]),
    (ELW, 'Temporary Site Fencing Plan', None, 12, 'NOT_STARTED', []),
    (HPC, 'Install Clinic Lighting and Small Power', 'siteEngineerOmar', -2, 'COMPLETED', [(CABLE, '240'), (BOARD, '1')]),
]

# (reference, project, task title, requester, required-date offset, items, final status, manager comment)
REQUESTS = [
    ('NCT-MR-001', NCT, 'Pour Level 3 Slab', 'siteEngineer', 7, [
        (RMC, '85', 'Pump-placed with a 3-hour set retarder'),
        (REBAR12, '4.2', 'Cut and bent per bar schedule BBS-L3-04'),
        (MESH, '60', 'Top layer, slab bays C to F'),
    ], 'APPROVED', 'Approved. Quantities match the Level 3 pour programme.'),
    ('NCT-MR-002', NCT, 'Install Ground-Floor Electrical Rough-In', 'siteEngineerLina', 20, [
        (CABLE, '650', 'Feeder runs per drawing E-101 rev C'),
        (CONDUIT, '900', 'Surface and in-slab runs'),
        (BOARD, '3', 'Boards DB-G1 to DB-G3'),
    ], 'APPROVED', 'Approved. Coordinate delivery windows with the MEP subcontractor.'),
    ('NCT-MR-003', NCT, 'Basement Waterproofing Inspection', 'siteEngineerLina', 4, [
        (SAND, '12', 'Protection screed over the basement membrane'),
    ], 'PENDING_APPROVAL', None),
    ('NCT-MR-004', NCT, 'Level 4 Blockwork Setting-Out', 'siteEngineer', 28, [
        (BLOCK, '2000', 'Internal partitions, Level 4'),
        (MORTAR, '70', 'Blockwork bedding'),
    ], 'MODIFICATION_REQUESTED', 'Please split by floor zone and confirm the block strength class with the structural engineer.'),
    ('NCT-MR-005', NCT, None, 'siteEngineer', 10, [
        (CEMENT, '400', 'General site stock replenishment'),
    ], 'REJECTED', 'Rejected. The site store still holds 300 bags; raise again after the monthly stock count.'),
    ('NCT-MR-006', NCT, 'Basement Waterproofing Inspection', 'siteEngineerLina', 12, [
        (CEMENT, '40', 'Repair mortar for membrane terminations'),
    ], 'DRAFT', None),
    ('RRB-MR-001', RRB, 'Excavate and Pour Strip Foundations', 'siteEngineerOmar', 2, [
        (RMC, '42', 'Strip footings F1 to F14'),
        (REBAR16, '2.8', 'Footing cages per bar schedule BBS-F-02'),
    ], 'APPROVED', 'Approved for immediate procurement.'),
    ('RRB-MR-002', RRB, 'Build Ground-Floor Blockwork', 'siteEngineerOmar', 8, [
        (BLOCK, '4800', 'Ground-floor external and party walls'),
        (MORTAR, '160', 'Blockwork bedding'),
    ], 'APPROVED', 'Approved. Phase deliveries to keep the laydown area clear.'),
    ('RRB-MR-003', RRB, 'First-Fix Plumbing', 'siteEngineer', 30, [
        (PPR, '320', 'Hot and cold water risers'),
        (DRAIN, '140', 'Soil and waste stacks'),
    ], 'PENDING_APPROVAL', None),
    ('ELW-MR-001', ELW, 'Prepare Pad Footing Reinforcement', 'siteEngineerLina', 18, [
        (REBAR16, '6', 'Pad footings P1 to P24'),
        (TIE, '120', 'Cage tying'),
    ], 'APPROVED', 'Approved.'),
    ('HPC-MR-001', HPC, 'Install Clinic Lighting and Small Power', 'siteEngineerOmar', 3, [
        (CABLE, '240', 'Sub-main to the clinic wing'),
        (BOARD, '1', 'Clinic wing board DB-C1'),
    ], 'APPROVED', 'Approved.'),
]

# (key, project, title, sources [(request ref, material, quantity)], suppliers, deadline days, final status)
RFQS = [
    ('R1', NCT, 'NCT Level 3 Slab - Ready-Mix Concrete', [('NCT-MR-001', RMC, '85')],
     ['supplierCrestline', 'supplier'], 5, 'ISSUED'),
    ('R2', NCT, 'NCT Level 3 Slab - Reinforcement', [('NCT-MR-001', REBAR12, '4.2'), ('NCT-MR-001', MESH, '60')],
     ['supplierMeridian'], 5, 'ISSUED'),
    ('R3', NCT, 'NCT Ground-Floor Electrical Rough-In Package',
     [('NCT-MR-002', CABLE, '650'), ('NCT-MR-002', CONDUIT, '900'), ('NCT-MR-002', BOARD, '3')],
     ['supplierHarborview'], 10, 'ISSUED'),
    ('R4', RRB, 'RRB Strip Foundations - Concrete', [('RRB-MR-001', RMC, '42')],
     ['supplierCrestline', 'supplier'], 4, 'ISSUED'),
    ('R5', RRB, 'RRB Strip Foundations - Reinforcement', [('RRB-MR-001', REBAR16, '2.8')],
     ['supplierMeridian'], 4, 'ISSUED'),
    ('R6', RRB, 'RRB Ground-Floor Blockwork Materials', [('RRB-MR-002', BLOCK, '4800'), ('RRB-MR-002', MORTAR, '160')],
     ['supplier', 'supplierCrestline'], 6, 'ISSUED'),
    ('R7', ELW, 'ELW Pad Footing Reinforcement', [('ELW-MR-001', REBAR16, '6')], ['supplierMeridian'], 14, 'DRAFT'),
    ('R8', ELW, 'ELW Tie Wire Supply', [('ELW-MR-001', TIE, '120')], ['supplierMeridian'], 14, 'CANCELLED'),
    ('R9', HPC, 'HPC Lighting and Power Materials', [('HPC-MR-001', CABLE, '240'), ('HPC-MR-001', BOARD, '1')],
     ['supplierHarborview'], 3, 'ISSUED'),
]

# (rfq, supplier, payment terms, {material: (quantity, unit price, delivery days)}, submit)
QUOTES = [
    ('R1', 'supplierCrestline', 'Net 30', {RMC: ('85', '395.00', 2)}, True),
    ('R1', 'supplier', 'Net 45', {RMC: ('85', '412.50', 3)}, True),
    ('R2', 'supplierMeridian', 'Net 30', {REBAR12: ('4.2', '3450.00', 5), MESH: ('60', '182.50', 4)}, True),
    ('R3', 'supplierHarborview', '50% on order, balance Net 30',
     {CABLE: ('650', '68.40', 7), CONDUIT: ('900', '4.15', 3), BOARD: ('3', '2850.00', 10)}, True),
    ('R4', 'supplierCrestline', 'Net 30', {RMC: ('42', '398.00', 1)}, True),
    ('R4', 'supplier', 'Net 45', {RMC: ('42', '405.00', 2)}, False),
    ('R5', 'supplierMeridian', 'Net 30', {REBAR16: ('2.8', '3420.00', 3)}, True),
    ('R6', 'supplier', 'Net 30', {BLOCK: ('4800', '3.85', 4), MORTAR: ('160', '21.50', 4)}, True),
    ('R6', 'supplierCrestline', 'Net 15', {BLOCK: ('4800', '4.10', 2), MORTAR: ('160', '19.75', 2)}, True),
    ('R9', 'supplierHarborview', 'Net 30', {CABLE: ('240', '69.90', 3), BOARD: ('1', '2895.00', 5)}, True),
]

# (rfq, awarded supplier, {material: ordered quantity})
ORDERS = [
    ('R1', 'supplierCrestline', {RMC: '85'}),
    ('R2', 'supplierMeridian', {REBAR12: '4.2', MESH: '60'}),
    ('R4', 'supplierCrestline', {RMC: '42'}),
    ('R5', 'supplierMeridian', {REBAR16: '2.8'}),
    ('R6', 'supplier', {BLOCK: '4800', MORTAR: '160'}),
    ('R9', 'supplierHarborview', {CABLE: '240', BOARD: '1'}),
]

# (rfq, receiving engineer, shipments in creation order)
# shipment: (expected offset, {material: shipped}, final status, {material: (received, accepted, manual discrepancies)})
DELIVERIES = [
    ('R1', 'siteEngineer', [
        (0, {RMC: '45'}, 'RECEIVED', {RMC: ('45', '45', [])}),
        (3, {RMC: '40'}, 'DELIVERED', None),
    ]),
    ('R2', 'siteEngineer', [(6, {REBAR12: '4.2', MESH: '60'}, 'PREPARING', None)]),
    ('R4', 'siteEngineerOmar', [(0, {RMC: '42'}, 'RECEIVED', {RMC: ('42', '42', [])})]),
    ('R5', 'siteEngineerOmar', [(0, {REBAR16: '2.8'}, 'RECEIVED', {REBAR16: ('2.8', '2.7', [
        {'type': 'DAMAGED', 'affectedQuantity': '0.1',
         'description': 'Two bars bent beyond tolerance during offloading.'}])})]),
    ('R6', 'siteEngineerOmar', [
        (0, {BLOCK: '2400', MORTAR: '80'}, 'RECEIVED', {BLOCK: ('2350', '2350', []), MORTAR: ('80', '80', [])}),
        (4, {BLOCK: '2400', MORTAR: '80'}, 'DISPATCHED', None),
    ]),
    ('R9', 'siteEngineerOmar', [(0, {CABLE: '240', BOARD: '1'}, 'RECEIVED',
                                 {CABLE: ('240', '240', []), BOARD: ('1', '1', [])})]),
]

# (key, creator, context type, context resolver key, participants, [(sender, text)])
CONVERSATIONS = [
    ('C1', 'manager', 'PROJECT', ('project', NCT), ['procurementOfficer', 'siteEngineer', 'siteEngineerLina'], [
        ('manager', 'The Level 3 slab pour is provisionally booked for next Thursday. Please confirm formwork sign-off by Tuesday.'),
        ('siteEngineer', 'Formwork inspection is scheduled for Monday morning. I will share the signed checklist straight after.'),
        ('procurementOfficer', 'The concrete order is with Crestline. The first 45 m3 has been received and the balance is due this week.'),
        ('siteEngineerLina', 'The Harborview quotation for the electrical rough-in is in and ready for comparison.'),
    ]),
    ('C2', 'procurementOfficer', 'RFQ', ('rfq', 'R1'), ['supplierCrestline'], [
        ('procurementOfficer', 'Can you confirm pump availability for a 06:30 start on pour day?'),
        ('supplierCrestline', 'Confirmed. A 42 m boom pump is reserved and we will batch from the Eastside plant.'),
    ]),
    ('C3', 'procurementOfficer', 'PO', ('order', 'R6'), ['supplier'], [
        ('procurementOfficer', 'The first blockwork delivery was two pallets short. Please add them to a later shipment.'),
        ('supplier', 'Apologies for the shortfall. The second truck is already on the road; we will schedule the missing pallets next.'),
    ]),
    ('C4', 'siteEngineerOmar', 'DELIVERY', ('delivery', 'R5'), ['supplierMeridian'], [
        ('siteEngineerOmar', 'Two 16 mm bars were bent beyond tolerance during offloading; I recorded them on the receipt.'),
        ('supplierMeridian', 'Noted, thank you. We will credit the damaged bars on the next invoice.'),
    ]),
]


STATE_FILE = 'showcase-state.json'
LOCK_FILE = 'showcase.lock'
ROLES = {'manager': 'MANAGER', 'siteEngineer': 'SITE_ENGINEER', 'procurementOfficer': 'PROCUREMENT_OFFICER',
         'supplier': 'SUPPLIER', 'siteEngineerLina': 'SITE_ENGINEER', 'siteEngineerOmar': 'SITE_ENGINEER',
         'procurementOfficerRana': 'PROCUREMENT_OFFICER', 'supplierCrestline': 'SUPPLIER',
         'supplierMeridian': 'SUPPLIER', 'supplierHarborview': 'SUPPLIER'}
TASK_ORDER = ['NOT_STARTED', 'IN_PROGRESS', 'COMPLETED']
SHIPMENT_ORDER = ['PREPARING', 'DISPATCHED', 'DELIVERED']


class SeedConflict(AcceptanceFailure):
    """Existing data is ambiguous or incompatible with the showcase plan; nothing further is written."""


def same_quantity(left, right):
    return left is not None and right is not None and Decimal(str(left)) == Decimal(str(right))


def atomic_write(path, text, mode=0o600):
    """Write via a sibling temp file and an atomic rename, so readers never see a partial file."""
    temp = path.with_name(f'.{path.name}.{os.getpid()}.{secrets.token_hex(4)}.tmp')
    try:
        with open(temp, 'x', encoding='utf-8', newline='\n') as handle:
            handle.write(text)
            handle.flush()
            os.fsync(handle.fileno())
        os.chmod(temp, mode)
        # Windows readers can briefly prevent atomic replacement even after our handles close.
        for attempt in range(4):
            try:
                os.replace(temp, path)
                break
            except PermissionError as error:
                if attempt == 3 or getattr(error, 'winerror', None) not in (5, 32, 33):
                    raise
                time.sleep(0.05 * (attempt + 1))
    finally:
        if temp.exists():
            temp.unlink()


class RunLock:
    """Run-wide, OS-released exclusive lock: a crashed run never leaves a stale lock behind."""

    def __init__(self, path):
        self.path = path
        self.handle = None

    def __enter__(self):
        handle = open(self.path, 'a+', encoding='utf-8')
        try:
            if os.name == 'nt':
                import msvcrt
                handle.seek(0)
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(handle.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            handle.close()
            raise SeedConflict('Another showcase seed run is in progress; refusing to run concurrently.') from None
        self.handle = handle
        return self

    def __exit__(self, *_):
        try:
            if os.name == 'nt':
                import msvcrt
                self.handle.seek(0)
                msvcrt.locking(self.handle.fileno(), msvcrt.LK_UNLCK, 1)
            else:
                import fcntl
                fcntl.flock(self.handle.fileno(), fcntl.LOCK_UN)
        finally:
            self.handle.close()
            self.handle = None


class Ledger:
    """Private map of deterministic showcase keys to server ids, scoped to one owned stack and database."""
    VERSION = 2

    def __init__(self, path, scope):
        self.path, self.scope, self.records = path, dict(scope), {}
        self.pending_requests = set()
        if path.exists():
            data = json.loads(path.read_text(encoding='utf-8'))
            if data.get('version') not in (1, self.VERSION) or data.get('scope') != self.scope:
                raise SeedConflict('The showcase state file belongs to another stack or format; refusing to reuse it.')
            self.records = data.get('records', {})
            if data['version'] == self.VERSION:
                pending = data.get('pendingRequests')
                if not isinstance(pending, list) or any(not isinstance(key, str) for key in pending):
                    raise SeedConflict('The showcase state file has invalid pending requests.')
                self.pending_requests = set(pending)

    def get(self, key):
        return self.records.get(key)

    def put(self, key, record_id, created):
        known = self.records.get(key)
        if known and known['id'] != record_id:
            raise SeedConflict(f'Showcase record {key} changed identity.')
        records = {**self.records, key: {'id': record_id, 'created': bool(created or (known and known['created']))}}
        self.save(records, self.pending_requests - {key})

    def begin_request(self, key, reference):
        if key in self.pending_requests:
            raise SeedConflict(f'Material Request {reference} has an unresolved header creation. '
                               'The API cannot identify an unmarked draft safely.')
        self.save(self.records, self.pending_requests | {key})

    def save(self, records, pending_requests):
        data = {'version': self.VERSION, 'scope': self.scope, 'records': records,
                'pendingRequests': sorted(pending_requests)}
        atomic_write(self.path, json.dumps(data, indent=1, sort_keys=True))
        self.records = records
        self.pending_requests = pending_requests


class Seeder:
    def __init__(self, sessions, today, ledger):
        self.s = sessions
        self.today = today
        self.ledger = ledger
        self.counts = {}
        self.materials = {}
        self.categories = {}
        self.supplier_ids = {}
        self.projects = {}
        self.tasks = {}
        self.requests = {}
        self.rfqs = {}
        self.orders = {}
        self.deliveries = {}

    def tally(self, kind, created):
        bucket = self.counts.setdefault(kind, [0, 0])
        bucket[0 if created else 1] += 1

    def day(self, offset):
        return (self.today + timedelta(days=offset)).isoformat()

    @staticmethod
    def pages(session, path):
        rows, page = [], 1
        while True:
            data = session.get(f"{path}{'&' if '?' in path else '?'}page={page}&pageSize=100")
            rows.extend(data['data'])
            if page >= data['page']['totalPages']:
                return rows
            page += 1

    @staticmethod
    def fetch(session, path, field):
        data = session.get(path, expected=(200, 404))
        return data if isinstance(data, dict) and field in data else None

    def resolve(self, kind, key, field, describe, *, lookup, candidates, compatible, create, legacy_key=None):
        """Find the one record for a deterministic key: ledger id first, then a scoped natural key, else create."""
        record = self.ledger.get(key)
        if record is None and legacy_key is not None:
            record = self.ledger.get(legacy_key)
        if record:
            row = lookup(record['id'])
            if row is None:
                raise SeedConflict(f'{describe} recorded by an earlier run no longer exists.')
            created = False
        else:
            rows = candidates()
            if len(rows) > 1:
                raise SeedConflict(f'{describe} is ambiguous: {len(rows)} matching records exist.')
            row, created = (rows[0], False) if rows else (None, True)
        if row is not None:
            problem = compatible(row)
            if problem:
                raise SeedConflict(f'{describe} exists but is incompatible ({problem}).')
        else:
            row = create()
        # Record immediately, so an interruption after this point resumes from the same id.
        self.ledger.put(key, row[field], created or bool(record and record['created']))
        self.tally(kind, created)
        return row

    # ---- Catalog and Supplier profiles -------------------------------------------------------
    def catalog(self):
        procurement = self.s['procurementOfficer']
        categories = self.pages(procurement, '/material-categories')
        materials = self.pages(procurement, '/materials')
        for category, entries in CATALOG.items():
            row = self.resolve(
                'material_categories', 'category:' + category, 'materialCategoryId', f'Material category "{category}"',
                lookup=lambda i: self.fetch(procurement, '/material-categories/' + i, 'materialCategoryId'),
                candidates=lambda: [r for r in categories if r['name'] == category],
                compatible=lambda r: None if r['name'] == category else 'name',
                create=lambda: procurement.call('POST', '/material-categories', body={'name': category}, expected=201)[0])
            category_id = self.categories[category] = row['materialCategoryId']
            for name, unit, specification in entries:
                row = self.resolve(
                    'materials', 'material:' + name, 'materialId', f'Material "{name}"',
                    lookup=lambda i: self.fetch(procurement, '/materials/' + i, 'materialId'),
                    candidates=lambda: [r for r in materials if r['name'] == name],
                    compatible=lambda r: ('category' if r['materialCategoryId'] != category_id
                                          else 'unit' if r['defaultUnit'] != unit else None),
                    create=lambda: procurement.call('POST', '/materials', expected=201, body={
                        'materialCategoryId': category_id, 'name': name, 'defaultUnit': unit,
                        'specification': specification})[0])
                self.materials[name] = row['materialId']

    def suppliers(self):
        for key, (company, listings) in SUPPLIERS.items():
            session = self.s[key]
            before = self.fetch(session, '/suppliers/me', 'supplierId')
            profile = before or supplier_profile(session, company)
            if profile['companyName'] != company or profile['status'] != 'ACTIVE':
                raise SeedConflict(f'The Supplier profile for "{company}" exists but is incompatible.')
            self.ledger.put('supplier:' + key, profile['supplierId'], before is None)
            self.tally('suppliers', before is None)
            self.supplier_ids[key] = profile['supplierId']
            own = self.pages(session, '/suppliers/me/materials')
            for material, code, availability, description in listings:
                material_id = self.materials[material]
                matches = [r for r in own if r['materialId'] == material_id]
                if len(matches) > 1:
                    raise SeedConflict(f'"{company}" lists "{material}" more than once.')
                if matches and matches[0].get('availabilityStatus') != availability:
                    raise SeedConflict(f'"{company}" lists "{material}" with a different availability.')
                if not matches:
                    session.call('POST', '/suppliers/me/materials', expected=201, body={
                        'materialId': material_id, 'supplierProductCode': code,
                        'availabilityStatus': availability, 'productDescription': description})
                self.tally('supplier_materials', not matches)

    # ---- Projects, members and Tasks ---------------------------------------------------------
    def projects_and_members(self):
        manager = self.s['manager']
        projects = self.pages(manager, '/projects')
        for name, members in PROJECTS.items():
            allowed = ('ACTIVE', 'COMPLETED') if name == HPC else ('ACTIVE',)
            row = self.resolve(
                'projects', 'project:' + name, 'projectId', f'Project "{name}"',
                lookup=lambda i: self.fetch(manager, '/projects/' + i, 'projectId'),
                candidates=lambda: [r for r in projects if r['name'] == name],
                compatible=lambda r: None if r['name'] == name and r['status'] in allowed else 'status',
                create=lambda: manager.call('POST', '/projects', body={'name': name}, expected=201)[0])
            project_id = self.projects[name] = row['projectId']
            if row['status'] == 'COMPLETED':
                continue
            current = {r['userId'] for r in self.pages(manager, f'/projects/{project_id}/members')}
            for key in members:
                missing = self.s[key].user_id not in current
                if missing:
                    manager.call('POST', f'/projects/{project_id}/members', body={'userId': self.s[key].user_id}, expected=201)
                self.tally('project_members', missing)

    def tasks_and_requirements(self):
        manager = self.s['manager']
        for project, title, assignee, due, target, requirements in TASKS:
            project_id = self.projects[project]
            assignee_id = self.s[assignee].user_id if assignee else None
            existing = self.pages(manager, f'/projects/{project_id}/tasks')

            def compatible(row):
                if row['projectId'] != project_id or row['title'] != title:
                    return 'project'
                if row.get('assignedToUserId') != assignee_id:
                    return 'assignee'
                return 'status' if TASK_ORDER.index(row['status']) > TASK_ORDER.index(target) else None

            def create():
                body = {'title': title, 'dueDate': self.day(due)}
                if assignee_id:
                    body['assignedToUserId'] = assignee_id
                return manager.call('POST', f'/projects/{project_id}/tasks', body=body, expected=201)[0]

            task = self.resolve(
                'tasks', f'task:{project}:{title}', 'taskId', f'Task "{title}" in "{project}"',
                lookup=lambda i: self.fetch(manager, '/tasks/' + i, 'taskId'),
                candidates=lambda: [r for r in existing if r['title'] == title],
                compatible=compatible, create=create)
            self.tasks[(project, title)] = task['taskId']
            writer = self.s[assignee] if assignee else manager
            path = f"/tasks/{task['taskId']}/material-requirements"
            lines = self.pages(writer, path)
            for material, quantity in requirements:
                matches = [r for r in lines if r['materialId'] == self.materials[material]]
                if len(matches) > 1:
                    raise SeedConflict(f'Task "{title}" has duplicate "{material}" requirements.')
                if matches and not same_quantity(matches[0]['requiredQuantity'], quantity):
                    raise SeedConflict(f'Task "{title}" has a different "{material}" requirement.')
                if not matches:
                    if task['status'] == 'COMPLETED':
                        raise SeedConflict(f'Completed Task "{title}" is missing showcase requirements.')
                    writer.call('POST', path, expected=201,
                                body={'materialId': self.materials[material], 'requiredQuantity': quantity})
                self.tally('task_material_requirements', not matches)

    def task_statuses(self):
        for project, title, assignee, _, target, _ in TASKS:
            session = self.s[assignee] if assignee else self.s['manager']
            path = '/tasks/' + self.tasks[(project, title)]
            task, tag = session.version('GET', path)
            if TASK_ORDER.index(task['status']) > TASK_ORDER.index(target):
                raise SeedConflict(f'Task "{title}" is beyond its showcase state.')
            while TASK_ORDER.index(task['status']) < TASK_ORDER.index(target):
                action = '/start' if task['status'] == 'NOT_STARTED' else '/complete'
                task, tag = session.version('POST', path + action, tag=tag)
                self.tally('task_transitions', True)

    # ---- Material Requests and decisions ----------------------------------------------------
    def material_requests(self):
        manager = self.s['manager']
        decisions = {'APPROVED': '/approve', 'REJECTED': '/reject', 'MODIFICATION_REQUESTED': '/request-modification'}
        for reference, project, task, requester, required, items, target, comment in REQUESTS:
            signer = self.s[requester]
            project_id = self.projects[project]
            task_id = self.tasks[(project, task)] if task else None
            request_key = f'request:{project_id}:{reference}'
            planned = {self.materials[m]: (q, f'{reference}: {specification}') for m, q, specification in items}
            unmarked_draft = False

            def candidates():
                nonlocal unmarked_draft
                rows = []
                for summary in self.pages(signer, f'/projects/{project_id}/material-requests'):
                    if summary['requestedByUserId'] != signer.user_id or summary.get('taskId') != task_id:
                        continue
                    if summary['status'] == 'DRAFT' and summary['itemCount'] == 0:
                        unmarked_draft = True
                        continue
                    detail = signer.get('/material-requests/' + summary['materialRequestId'])
                    if any(i['materialId'] in planned and i.get('specification') == planned[i['materialId']][1]
                           for i in detail['items']):
                        rows.append(detail)
                return rows

            def compatible(row):
                if row['projectId'] != project_id or row['requestedByUserId'] != signer.user_id:
                    return 'owner'
                if row.get('taskId') != task_id:
                    return 'task'
                if any(i['materialId'] not in planned
                       or not same_quantity(i['requestedQuantity'], planned[i['materialId']][0])
                       or i.get('specification') != planned[i['materialId']][1] for i in row['items']):
                    return 'items'
                status = row['status']
                if status != 'DRAFT' and {i['materialId'] for i in row['items']} != planned.keys():
                    return 'items'
                if status in decisions and status != target:
                    return 'decision'
                if status == 'PENDING_APPROVAL' and target == 'DRAFT':
                    return 'status'
                return None

            def create():
                if unmarked_draft and request_key not in self.ledger.pending_requests:
                    raise SeedConflict(f'Material Request {reference} may already have an unmarked draft. '
                                       'The API cannot prove which operation created it.')
                self.ledger.begin_request(request_key, reference)
                body = {'requiredDate': self.day(required)}
                if task_id:
                    body['taskId'] = task_id
                draft = signer.call('POST', f'/projects/{project_id}/material-requests', body=body, expected=201)[0]
                if draft['status'] != 'DRAFT' or compatible(draft) is not None:
                    raise SeedConflict(f'Material Request {reference} returned an incompatible draft.')
                return draft

            row = self.resolve(
                'material_requests', request_key, 'materialRequestId', f'Material Request {reference}',
                lookup=lambda i: self.fetch(signer, '/material-requests/' + i, 'materialRequestId'),
                candidates=candidates, compatible=compatible, create=create, legacy_key='request:' + reference)
            path = '/material-requests/' + row['materialRequestId']
            detail, tag = signer.version('GET', path)
            if detail['status'] == 'DRAFT':
                present = {i['materialId'] for i in detail['items']}
                for material, quantity, specification in items:
                    if self.materials[material] not in present:
                        detail, tag = signer.version('POST', path + '/items', expected=201, tag=tag, body={
                            'materialId': self.materials[material], 'requestedQuantity': quantity,
                            'specification': f'{reference}: {specification}'})
                if target != 'DRAFT':
                    detail, tag = signer.version('POST', path + '/submit', tag=tag)
            if detail['status'] == 'PENDING_APPROVAL' and target in decisions:
                _, manager_tag = manager.version('GET', path)
                detail, _ = manager.version('POST', path + decisions[target], tag=manager_tag, body={'comments': comment})
                self.tally('material_request_decisions', True)
            require(detail['status'] == target, f'{reference} ended in an unexpected state.')
            self.requests[reference] = {i['materialId']: i['materialRequestItemId'] for i in detail['items']}

    # ---- RFQs, quotations and Purchase Orders -----------------------------------------------
    def rfqs_and_quotes(self):
        procurement = self.s['procurementOfficer']
        deadline_base = datetime.now(timezone.utc).replace(microsecond=0)
        for key, project, title, sources, suppliers, deadline, target in RFQS:
            project_id = self.projects[project]
            planned_sources = {self.requests[ref][self.materials[m]]: q for ref, m, q in sources}
            planned_suppliers = {self.supplier_ids[s] for s in suppliers}

            def candidates():
                return [procurement.get('/rfqs/' + r['rfqId']) for r in self.pages(procurement, f'/projects/{project_id}/rfqs')
                        if r['title'] == title]

            def compatible(row):
                if row['projectId'] != project_id or row['title'] != title or row['currencyCode'] != 'ILS':
                    return 'identity'
                actual = {s['materialRequestItemId']: s['allocatedQuantity'] for s in row['sources']}
                if actual.keys() != planned_sources.keys() or any(
                        not same_quantity(actual[i], q) for i, q in planned_sources.items()):
                    return 'sources'
                if {s['supplierId'] for s in row['suppliers']} != planned_suppliers:
                    return 'suppliers'
                if row['status'] == 'CANCELLED' and target != 'CANCELLED' or row['status'] == 'ISSUED' and target == 'DRAFT':
                    return 'status'
                return None

            def create():
                # Never create a second RFQ for demand an unrecorded RFQ already allocated.
                demand = {d['materialRequestItemId']: d['availableQuantity']
                          for d in self.pages(procurement, f'/projects/{project_id}/rfq-source-items')}
                if any(i not in demand or Decimal(demand[i]) < Decimal(q) for i, q in planned_sources.items()):
                    raise SeedConflict(f'RFQ "{title}" demand is already allocated by another RFQ.')
                return procurement.call('POST', f'/projects/{project_id}/rfqs', expected=201, body={
                    'title': title, 'currencyCode': 'ILS',
                    'submissionDeadline': (deadline_base + timedelta(days=deadline)).isoformat().replace('+00:00', 'Z'),
                    'sources': [{'materialRequestItemId': i, 'allocatedQuantity': q} for i, q in planned_sources.items()],
                    'supplierIds': sorted(planned_suppliers)})[0]

            row = self.resolve(
                'rfqs', 'rfq:' + key, 'rfqId', f'RFQ "{title}"',
                lookup=lambda i: self.fetch(procurement, '/rfqs/' + i, 'rfqId'),
                candidates=candidates, compatible=compatible, create=create)
            rfq_id = self.rfqs[key] = row['rfqId']
            detail, tag = procurement.version('GET', '/rfqs/' + rfq_id)
            if detail['status'] == 'DRAFT' and target in ('ISSUED', 'CANCELLED'):
                detail, tag = procurement.version('POST', f'/rfqs/{rfq_id}/issue', tag=tag)
            if detail['status'] == 'ISSUED' and target == 'CANCELLED':
                detail, tag = procurement.version('POST', f'/rfqs/{rfq_id}/cancel', tag=tag)
            require(detail['status'] == target, f'{title} ended in an unexpected state.')

        for rfq, supplier, terms, lines, submit in QUOTES:
            session = self.s[supplier]
            workspace = session.get(f'/supplier/rfqs/{self.rfqs[rfq]}/quotations')
            items = {line['materialId']: line['rfqItemId'] for line in workspace['items']}
            planned = {items[self.materials[m]]: (q, p) for m, (q, p, _) in lines.items()}

            def compatible(row):
                actual = {i['rfqItemId']: (i['offeredQuantity'], i['unitPrice']) for i in row['items']}
                if row['rfqId'] != self.rfqs[rfq] or actual.keys() != planned.keys() or any(
                        not (same_quantity(actual[i][0], q) and same_quantity(actual[i][1], p)) for i, (q, p) in planned.items()):
                    return 'lines'
                return 'status' if row['status'] == 'SUBMITTED' and not submit else None

            quote = self.resolve(
                'quotations', f'quote:{rfq}:{supplier}', 'quotationId', f'Quotation from {SUPPLIERS[supplier][0]} for {rfq}',
                lookup=lambda i: self.fetch(session, '/supplier/quotations/' + i, 'quotationId'),
                candidates=lambda: [session.get('/supplier/quotations/' + workspace['quotationId'])] if workspace.get('quotationId') else [],
                compatible=compatible,
                create=lambda: session.call('POST', f'/supplier/rfqs/{self.rfqs[rfq]}/quotations', expected=201, body={
                    'currencyCode': 'ILS', 'paymentTerms': terms,
                    'items': [{'rfqItemId': items[self.materials[m]], 'offeredQuantity': q, 'unitPrice': p,
                               'estimatedDeliveryDays': d} for m, (q, p, d) in lines.items()]})[0])
            detail, tag = session.version('GET', '/supplier/quotations/' + quote['quotationId'])
            if submit and detail['status'] == 'DRAFT':
                detail, _ = session.version('POST', f"/supplier/quotations/{quote['quotationId']}/submit", tag=tag)
            require(detail['status'] == ('SUBMITTED' if submit else 'DRAFT'), 'A quotation ended in an unexpected state.')

    def purchase_orders(self):
        procurement = self.s['procurementOfficer']
        titles = {key: title for key, _, title, *_ in RFQS}
        prices = {(rfq, supplier): {m: p for m, (_, p, _) in lines.items()} for rfq, supplier, _, lines, _ in QUOTES}
        summaries = None
        for rfq, supplier, quantities in ORDERS:
            company = SUPPLIERS[supplier][0]
            planned = {m: (q, prices[(rfq, supplier)][m]) for m, q in quantities.items()}

            def compatible(row):
                order = row['order']
                actual = {i['materialName']: (i['orderedQuantity'], i['unitPrice']) for i in row['items']}
                if order['rfqTitle'] != titles[rfq] or order['supplierName'] != company or actual.keys() != planned.keys():
                    return 'identity'
                return None if all(same_quantity(actual[m][0], q) and same_quantity(actual[m][1], p)
                                   for m, (q, p) in planned.items()) else 'lines'

            def candidates():
                nonlocal summaries
                summaries = summaries if summaries is not None else self.pages(procurement, '/purchase-orders')
                return [procurement.get('/purchase-orders/' + r['purchaseOrderId']) for r in summaries
                        if r['rfqTitle'] == titles[rfq] and r['supplierName'] == company]

            def create():
                comparison, comparison_tag = procurement.version('GET', f'/rfqs/{self.rfqs[rfq]}/quotation-comparison')
                remaining = {d['materialName']: d['remainingQuantity'] for d in comparison['demand']}
                if any(not same_quantity(remaining.get(m), q) for m, q in quantities.items()):
                    raise SeedConflict(f'RFQ {rfq} is already partly ordered by an unrecorded Purchase Order.')
                offers = [o for o in comparison['offers'] if o['supplierName'] == company]
                if len(offers) != 1:
                    raise SeedConflict(f'RFQ {rfq} does not have exactly one offer from {company}.')
                body = {'quotationId': offers[0]['quotationId'],
                        'items': [{'quotationItemId': line['quotationItemId'], 'orderedQuantity': quantities[line['materialName']]}
                                  for line in offers[0]['items'] if line['materialName'] in quantities]}
                order_id = procurement.call('POST', f'/rfqs/{self.rfqs[rfq]}/purchase-orders', expected=201,
                                            body=body, tag=comparison_tag)[0]['order']['purchaseOrderId']
                return procurement.get('/purchase-orders/' + order_id)

            row = self._resolve_order(rfq, procurement, candidates, compatible, create)
            self.orders[rfq] = row['order']['purchaseOrderId']

    def _resolve_order(self, rfq, procurement, candidates, compatible, create):
        # OrderDetail nests its id, so adapt it to resolve()'s flat id field.
        def flat(row):
            return None if row is None else {**row, 'purchaseOrderId': row['order']['purchaseOrderId']}
        return self.resolve(
            'purchase_orders', 'order:' + rfq, 'purchaseOrderId', f'Purchase Order for {rfq}',
            lookup=lambda i: flat(self.fetch(procurement, '/purchase-orders/' + i, 'order')),
            candidates=lambda: [flat(r) for r in candidates()], compatible=compatible, create=lambda: flat(create()))

    # ---- Shipments and receiving ------------------------------------------------------------
    def deliveries_and_receipts(self):
        supplier_of = {rfq: supplier for rfq, supplier, _ in ORDERS}
        for rfq, receiver_key, shipments in DELIVERIES:
            supplier, receiver = self.s[supplier_of[rfq]], self.s[receiver_key]
            order_id = self.orders[rfq]
            workspace_path = f'/supplier/purchase-orders/{order_id}/deliveries'
            recorded = {self.ledger.get(f'delivery:{rfq}:{i}')['id'] for i in range(len(shipments))
                        if self.ledger.get(f'delivery:{rfq}:{i}')}
            for index, (expected, quantities, target, receipt) in enumerate(shipments):
                final = 'DELIVERED' if target == 'RECEIVED' else target

                def flat(detail):
                    return None if detail is None else {**detail, 'deliveryId': detail['shipment']['deliveryId']}

                def compatible(row):
                    shipped = {i['materialName']: i['shippedQuantity'] for i in row['items']}
                    if row['shipment']['order']['purchaseOrderId'] != order_id or shipped.keys() != quantities.keys() or any(
                            not same_quantity(shipped[m], q) for m, q in quantities.items()):
                        return 'lines'
                    if SHIPMENT_ORDER.index(row['shipment']['status']) > SHIPMENT_ORDER.index(final):
                        return 'status'
                    if target != 'RECEIVED' and any(i['receivedQuantity'] is not None for i in row['items']):
                        return 'receipt'
                    return None

                def candidates():
                    workspace = supplier.get(workspace_path)
                    rows = [flat(supplier.get('/supplier/deliveries/' + s['deliveryId'])) for s in workspace['shipments']
                            if s['deliveryId'] not in recorded]
                    return [r for r in rows if compatible(r) is None]

                def create():
                    workspace, tag = supplier.version('GET', workspace_path)
                    lines = {l['materialName']: l for l in workspace['lines']}
                    if any(m not in lines or Decimal(lines[m]['availableToShip']) < Decimal(q) for m, q in quantities.items()):
                        raise SeedConflict(f'Purchase Order for {rfq} has no capacity left for showcase shipment {index + 1}.')
                    delivery_id = supplier.version('POST', workspace_path, expected=201, tag=tag, body={
                        'expectedDeliveryDate': self.day(expected),
                        'items': [{'purchaseOrderItemId': lines[m]['purchaseOrderItemId'], 'shippedQuantity': q}
                                  for m, q in quantities.items()]})[0]['shipment']['deliveryId']
                    return flat(supplier.get('/supplier/deliveries/' + delivery_id))

                row = self.resolve(
                    'deliveries', f'delivery:{rfq}:{index}', 'deliveryId', f'Shipment {index + 1} for {rfq}',
                    lookup=lambda i: flat(self.fetch(supplier, '/supplier/deliveries/' + i, 'shipment')),
                    candidates=candidates, compatible=compatible, create=create)
                delivery_id = row['deliveryId']
                recorded.add(delivery_id)
                self.deliveries.setdefault(rfq, delivery_id)
                own = '/supplier/deliveries/' + delivery_id
                shipment, tag = supplier.version('GET', own)
                status = shipment['shipment']['status']
                if status == 'PREPARING' and final != 'PREPARING':
                    shipment, tag = supplier.version('POST', own + '/dispatch', tag=tag)
                    status = shipment['shipment']['status']
                if status == 'DISPATCHED' and final == 'DELIVERED':
                    shipment, tag = supplier.version('POST', own + '/deliver', tag=tag)
                    status = shipment['shipment']['status']
                require(status == final, 'A shipment ended in an unexpected state.')
                if target != 'RECEIVED':
                    continue
                path = '/deliveries/' + delivery_id
                for material, (received, accepted, discrepancies) in receipt.items():
                    detail, receipt_tag = receiver.version('GET', path)
                    item = next(r for r in detail['items'] if r['materialName'] == material)
                    pending = item['receivedQuantity'] is None
                    if pending:
                        receiver.version('POST', f"{path}/items/{item['deliveryItemId']}/receive", tag=receipt_tag, body={
                            'receivedQuantity': received, 'acceptedQuantity': accepted, 'discrepancies': discrepancies})
                    elif not (same_quantity(item['receivedQuantity'], received) and same_quantity(item['acceptedQuantity'], accepted)):
                        raise SeedConflict(f'Shipment {index + 1} for {rfq} has a different confirmed receipt.')
                    self.tally('delivery_receipts', pending)

    # ---- Messaging, notifications and completion --------------------------------------------
    def conversations(self):
        resolve = {'project': self.projects, 'rfq': self.rfqs, 'order': self.orders, 'delivery': self.deliveries}
        for key, creator, context, (kind, ref), participants, messages in CONVERSATIONS:
            owner = self.s[creator]
            resource = resolve[kind][ref]
            members = {self.s[p].user_id for p in participants} | {owner.user_id}

            def flat(history):
                return None if history is None else {**history['conversation'], 'messages': history['messages']}

            def compatible(row):
                if row['context']['contextType'] != context or row['context']['resourceId'] != resource:
                    return 'context'
                return None if members == {p['userId'] for p in row['participants']} else 'participants'

            def candidates():
                rows = (flat(owner.get('/conversations/' + t['conversationId'])) for t in self.pages(owner, '/conversations')
                        if t['context']['contextType'] == context and t['context']['resourceId'] == resource)
                return [row for row in rows if compatible(row) is None]

            def create():
                thread = owner.call('POST', '/conversations', expected=201, body={
                    'contextType': context, 'resourceId': resource,
                    'participantIds': [self.s[p].user_id for p in participants]})[0]
                row = flat(owner.get('/conversations/' + thread['conversationId']))
                if compatible(row) is not None:
                    raise SeedConflict(f'Conversation {key} returned an incompatible thread.')
                return row

            row = self.resolve(
                'conversations', 'conversation:' + key, 'conversationId', f'Conversation {key}',
                lookup=lambda i: flat(self.fetch(owner, '/conversations/' + i, 'conversation')),
                candidates=candidates,
                compatible=compatible, create=create)
            path = '/conversations/' + row['conversationId']
            sent = {(m['senderUserId'], m['content']) for m in row['messages']}
            for index, (sender, text) in enumerate(messages):
                missing = (self.s[sender].user_id, text) not in sent
                if missing:
                    # A deterministic client id makes a retried send idempotent server-side.
                    client_id = str(uuid.uuid5(NAMESPACE, f'{key}:{index}'))
                    self.s[sender].call('POST', path + '/messages', expected=(200, 201),
                                        body={'content': text, 'clientMessageId': client_id})
                self.tally('messages', missing)

    def complete_project(self):
        manager = self.s['manager']
        path = '/projects/' + self.projects[HPC]
        project, tag = manager.version('GET', path)
        if project['status'] != 'COMPLETED':
            project, _ = manager.version('POST', path + '/complete', body={'expectedProjectRevision': tag[1:-1]})
            self.tally('project_completions', True)
        require(project['status'] == 'COMPLETED', 'The Harbor Point project did not complete.')

    def run(self, report=print):
        steps = [self.catalog, self.suppliers, self.projects_and_members, self.tasks_and_requirements,
                 self.material_requests, self.rfqs_and_quotes, self.purchase_orders, self.deliveries_and_receipts,
                 self.task_statuses, self.conversations, self.complete_project]
        for step in steps:
            step()
            report('PASS: showcase step ' + step.__name__.replace('_', ' ') + '.')
        report('INFO: notification read state preserved because the API does not identify seeder-created events.')


def ensure_private_accounts(private=None):
    """Add missing showcase identities to the private, git-ignored fixture without rotating any existing value."""
    path = (private or stack.PRIVATE) / 'demo-identity.json'
    fixture = json.loads(path.read_text(encoding='utf-8'))
    accounts = fixture.setdefault('showcaseAccounts', {})
    if not isinstance(accounts, dict) or set(accounts) - set(SHOWCASE_ACCOUNTS):
        raise SeedConflict('The private showcase fixture has unexpected entries.')
    changed = False
    for key, email in SHOWCASE_ACCOUNTS.items():
        if key not in accounts:
            accounts[key] = {'email': email, 'password': secrets.token_urlsafe(32)}
            changed = True
        entry = accounts[key]
        if entry.get('email') != email or not isinstance(entry.get('password'), str) or len(entry['password']) < 32:
            raise SeedConflict('The private showcase fixture has an unexpected or weak identity.')
    if changed:
        # Mounted into the tools container as a Compose secret; the private directory ACL protects it.
        atomic_write(path, json.dumps(fixture), mode=0o644)
    return fixture


def open_session(identity, role, factory=Session):
    """Verify the authenticated business user's public claims and revoke failed sessions."""
    session = factory.__new__(factory)
    session.secret = None
    try:
        factory.__init__(session, identity, role)
        current = session.get('/me')
        user = current.get('user') if isinstance(current, dict) else None
        if not isinstance(user, dict) or not isinstance(user.get('fullName'), str) or not user['fullName'].strip():
            raise SeedConflict('The showcase session returned an invalid user profile.')
        if user.get('roles') != [role]:
            raise SeedConflict('The showcase session returned an incompatible role.')
        try:
            ids = [getattr(session, 'user_id', None), user.get('id'), user.get('organizationId')]
            if not all(isinstance(value, str) for value in ids):
                raise ValueError()
            initial_id, current_id, organization_id = (uuid.UUID(value) for value in ids)
            if not all((initial_id.int, current_id.int, organization_id.int)):
                raise ValueError()
        except ValueError:
            raise SeedConflict('The showcase session is missing a valid user or business organization ID.') from None
        if current_id != initial_id:
            raise SeedConflict('The showcase session returned a different authenticated user.')
        session.user_id = str(current_id)
        session.organization_id = str(organization_id)
        return session
    except BaseException:
        if getattr(session, 'secret', None):
            try:
                session.logout()
            except Exception:
                pass
        raise


def validate_session_group(sessions):
    buyer_organization = sessions['manager'].organization_id
    suppliers = [session.organization_id for key, session in sessions.items() if ROLES[key] == 'SUPPLIER']
    if any(session.organization_id != buyer_organization
           for key, session in sessions.items() if ROLES[key] != 'SUPPLIER'):
        raise SeedConflict('The showcase buyer accounts do not share the graduation organization.')
    if buyer_organization in suppliers or len(set(suppliers)) != len(suppliers):
        raise SeedConflict('The showcase supplier organizations are incompatible.')
    if len({session.user_id for session in sessions.values()}) != len(sessions):
        raise SeedConflict('Two showcase identities resolved to the same user.')


def close_sessions(sessions):
    """Revoke every opened session; returns how many could not be revoked."""
    failures = 0
    for session in list(sessions.values()):
        try:
            session.logout()
        except Exception:
            failures += 1
    sessions.clear()
    return failures


def provision_identities():
    stack.ownership()
    try:
        output = stack.compose('run', '--rm', '--no-deps', 'tools', 'seed-showcase-identities', capture=True)
    except subprocess.CalledProcessError as error:
        phase = re.search(r'phase=([a-z-]+)', error.output or '')
        raise AcceptanceFailure('Guarded showcase identity seed failed at ' + (phase[1] if phase else 'operator-start') + '.') from None
    counts = re.search(r'SHOWCASE: identities created=(\d+); reused=(\d+)\.', output)
    require(counts is not None, 'The showcase identity seed returned no result.')
    print(f'PASS: guarded showcase identities (created {counts[1]}, reused {counts[2]}).')


def main():
    values = stack.settings()
    require(values['BUILDPRO_BIND_ADDRESS'] == '127.0.0.1', 'Use the owned loopback stack for showcase data.')
    with RunLock(stack.PRIVATE / LOCK_FILE):
        stack.check_local_engine()
        stack.health()
        fixture = ensure_private_accounts()
        stack.compose('--profile', 'operations', 'build', 'tools', quiet=True)
        provision_identities()
        ledger = Ledger(stack.PRIVATE / STATE_FILE,
                        {'project': values['BUILDPRO_PROJECT'], 'database': values['BUILDPRO_DATABASE']})
        identities = {**fixture['graduationAccounts'], **fixture['showcaseAccounts']}
        sessions = {}
        try:
            for key, role in ROLES.items():
                sessions[key] = open_session(identities[key], role)
            validate_session_group(sessions)
            seeder = Seeder(sessions, datetime.now(timezone.utc).date(), ledger)
            seeder.run()
        finally:
            if close_sessions(sessions):
                print('WARNING: some showcase sessions could not be revoked; they expire on their own.', file=sys.stderr)
    print('Showcase records (created / reused):')
    for kind, (created, reused) in seeder.counts.items():
        print(f'  {kind}: {created} / {reused}')


if __name__ == '__main__':
    try:
        main()
    except AcceptanceFailure as error:
        print('FAIL: ' + str(error), file=sys.stderr)
        sys.exit(1)
    except (OSError, ValueError, LookupError, TypeError, StopIteration, subprocess.SubprocessError):
        print('FAIL: showcase stack or response shape unavailable. Check the sanitized stack status.', file=sys.stderr)
        sys.exit(1)
