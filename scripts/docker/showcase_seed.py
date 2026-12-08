"""Idempotently populate the owned local Docker stack with a connected BuildPro showcase scenario.

Development/demo only. Every write goes through the real /api/v1 endpoints as the role that owns the
action, so lifecycle rules, authorization and generated notifications stay authentic. The only direct
database step is the guarded ContainerTools `seed-showcase-identities` operation, which adds fictional
accounts that the API cannot provision. Re-running reuses existing records by natural key and only
advances workflows that are behind; it never deletes, resets or rewrites existing data.

Usage (after `python scripts/docker/stack.py up` and `seed-graduation`):
    python scripts/docker/showcase_seed.py

Never prints passwords, session values, response bodies or connection values.
"""
from datetime import datetime, timedelta, timezone
from decimal import Decimal
import json
import re
import secrets
import subprocess
import sys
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


class Seeder:
    def __init__(self, sessions, today):
        self.s = sessions
        self.today = today
        self.counts = {}
        self.materials = {}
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

    # ---- Catalog and Supplier profiles -------------------------------------------------------
    def catalog(self):
        procurement = self.s['procurementOfficer']
        categories = {row['name']: row['materialCategoryId'] for row in self.pages(procurement, '/material-categories')}
        materials = {row['name']: row for row in self.pages(procurement, '/materials')}
        for category, entries in CATALOG.items():
            created = category not in categories
            if created:
                categories[category] = procurement.call('POST', '/material-categories', body={'name': category},
                                                        expected=201)[0]['materialCategoryId']
            self.tally('material_categories', created)
            for name, unit, specification in entries:
                created = name not in materials
                if created:
                    materials[name] = procurement.call('POST', '/materials', expected=201, body={
                        'materialCategoryId': categories[category], 'name': name,
                        'defaultUnit': unit, 'specification': specification})[0]
                self.tally('materials', created)
                self.materials[name] = materials[name]['materialId']

    def suppliers(self):
        for key, (company, listings) in SUPPLIERS.items():
            session = self.s[key]
            before = session.get('/suppliers/me', expected=(200, 404))
            profile = supplier_profile(session, company)
            self.tally('suppliers', not (isinstance(before, dict) and 'supplierId' in before))
            require(profile['status'] == 'ACTIVE', 'A showcase Supplier profile is not active.')
            self.supplier_ids[key] = profile['supplierId']
            own = {row['materialId'] for row in self.pages(session, '/suppliers/me/materials')}
            for material, code, availability, description in listings:
                created = self.materials[material] not in own
                if created:
                    session.call('POST', '/suppliers/me/materials', expected=201, body={
                        'materialId': self.materials[material], 'supplierProductCode': code,
                        'availabilityStatus': availability, 'productDescription': description})
                self.tally('supplier_materials', created)

    # ---- Projects, members and Tasks ---------------------------------------------------------
    def projects_and_members(self):
        manager = self.s['manager']
        existing = {}
        for row in self.pages(manager, '/projects'):
            existing.setdefault(row['name'], row)
        for name, members in PROJECTS.items():
            created = name not in existing
            if created:
                existing[name] = manager.call('POST', '/projects', body={'name': name}, expected=201)[0]
            self.tally('projects', created)
            project_id = existing[name]['projectId']
            self.projects[name] = project_id
            current = {row['userId'] for row in self.pages(manager, f'/projects/{project_id}/members')}
            for key in members:
                created = self.s[key].user_id not in current
                if created:
                    manager.call('POST', f'/projects/{project_id}/members', body={'userId': self.s[key].user_id},
                                 expected=201)
                self.tally('project_members', created)

    def tasks_and_requirements(self):
        manager = self.s['manager']
        for project, title, assignee, due, _, requirements in TASKS:
            project_id = self.projects[project]
            existing = {row['title']: row for row in self.pages(manager, f'/projects/{project_id}/tasks')}
            created = title not in existing
            if created:
                body = {'title': title, 'dueDate': self.day(due)}
                if assignee:
                    body['assignedToUserId'] = self.s[assignee].user_id
                existing[title] = manager.call('POST', f'/projects/{project_id}/tasks', body=body, expected=201)[0]
            self.tally('tasks', created)
            task = existing[title]
            self.tasks[(project, title)] = task['taskId']
            writer = self.s[assignee] if assignee else manager
            path = f"/tasks/{task['taskId']}/material-requirements"
            lines = {row['materialId'] for row in self.pages(writer, path)}
            for material, quantity in requirements:
                created = self.materials[material] not in lines
                if created:
                    require(task['status'] != 'COMPLETED', 'A completed Task is missing showcase requirements.')
                    writer.call('POST', path, expected=201,
                                body={'materialId': self.materials[material], 'requiredQuantity': quantity})
                self.tally('task_material_requirements', created)

    def task_statuses(self):
        for project, title, assignee, _, target, _ in TASKS:
            session = self.s[assignee] if assignee else self.s['manager']
            path = '/tasks/' + self.tasks[(project, title)]
            task, tag = session.version('GET', path)
            order = ['NOT_STARTED', 'IN_PROGRESS', 'COMPLETED']
            while order.index(task['status']) < order.index(target):
                action = '/start' if task['status'] == 'NOT_STARTED' else '/complete'
                task, tag = session.version('POST', path + action, tag=tag)
                self.tally('task_transitions', True)

    # ---- Material Requests and decisions ----------------------------------------------------
    def find_request(self, session, project_id, reference):
        for row in self.pages(session, f'/projects/{project_id}/material-requests'):
            detail = session.get('/material-requests/' + row['materialRequestId'])
            if any((item.get('specification') or '').startswith(reference + ':') for item in detail['items']):
                return detail
        return None

    def material_requests(self):
        manager = self.s['manager']
        for reference, project, task, requester, required, items, target, comment in REQUESTS:
            signer = self.s[requester]
            project_id = self.projects[project]
            detail = self.find_request(signer, project_id, reference)
            self.tally('material_requests', detail is None)
            if detail is None:
                body = {'requiredDate': self.day(required)}
                if task:
                    body['taskId'] = self.tasks[(project, task)]
                detail = signer.call('POST', f'/projects/{project_id}/material-requests', body=body, expected=201)[0]
            path = '/material-requests/' + detail['materialRequestId']
            detail, tag = signer.version('GET', path)
            if detail['status'] == 'DRAFT':
                present = {item['materialId'] for item in detail['items']}
                for material, quantity, specification in items:
                    if self.materials[material] not in present:
                        detail, tag = signer.version('POST', path + '/items', expected=201, tag=tag, body={
                            'materialId': self.materials[material], 'requestedQuantity': quantity,
                            'specification': f'{reference}: {specification}'})
                if target != 'DRAFT':
                    detail, tag = signer.version('POST', path + '/submit', tag=tag)
            if detail['status'] == 'PENDING_APPROVAL' and target not in ('DRAFT', 'PENDING_APPROVAL'):
                action = {'APPROVED': '/approve', 'REJECTED': '/reject',
                          'MODIFICATION_REQUESTED': '/request-modification'}[target]
                _, manager_tag = manager.version('GET', path)
                detail, _ = manager.version('POST', path + action, tag=manager_tag, body={'comments': comment})
                self.tally('material_request_decisions', True)
            require(detail['status'] == target, f'{reference} ended in an unexpected state.')
            self.requests[reference] = {item['materialId']: item['materialRequestItemId'] for item in detail['items']}

    # ---- RFQs, quotations and Purchase Orders -----------------------------------------------
    def rfqs_and_quotes(self):
        procurement = self.s['procurementOfficer']
        deadline_base = datetime.now(timezone.utc).replace(microsecond=0)
        for key, project, title, sources, suppliers, deadline, target in RFQS:
            project_id = self.projects[project]
            existing = {row['title']: row for row in self.pages(procurement, f'/projects/{project_id}/rfqs')}
            created = title not in existing
            if created:
                existing[title] = procurement.call('POST', f'/projects/{project_id}/rfqs', expected=201, body={
                    'title': title, 'currencyCode': 'ILS',
                    'submissionDeadline': (deadline_base + timedelta(days=deadline)).isoformat().replace('+00:00', 'Z'),
                    'sources': [{'materialRequestItemId': self.requests[ref][self.materials[material]],
                                 'allocatedQuantity': quantity} for ref, material, quantity in sources],
                    'supplierIds': [self.supplier_ids[s] for s in suppliers]})[0]
            self.tally('rfqs', created)
            rfq_id = existing[title]['rfqId']
            self.rfqs[key] = rfq_id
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
            quotation_id = workspace.get('quotationId')
            self.tally('quotations', quotation_id is None)
            if quotation_id is None:
                quotation_id = session.call('POST', f'/supplier/rfqs/{self.rfqs[rfq]}/quotations', expected=201, body={
                    'currencyCode': 'ILS', 'paymentTerms': terms,
                    'items': [{'rfqItemId': items[self.materials[m]], 'offeredQuantity': q, 'unitPrice': p,
                               'estimatedDeliveryDays': d} for m, (q, p, d) in lines.items()]})[0]['quotationId']
            quote, tag = session.version('GET', '/supplier/quotations/' + quotation_id)
            if submit and quote['status'] == 'DRAFT':
                quote, _ = session.version('POST', f'/supplier/quotations/{quotation_id}/submit', tag=tag)
            require(quote['status'] == ('SUBMITTED' if submit else 'DRAFT'), 'A quotation ended in an unexpected state.')

    def purchase_orders(self):
        procurement = self.s['procurementOfficer']
        summaries = self.pages(procurement, '/purchase-orders')
        titles = {key: title for key, _, title, *_ in RFQS}
        for rfq, supplier, quantities in ORDERS:
            company = SUPPLIERS[supplier][0]
            match = next((row for row in summaries if row['rfqTitle'] == titles[rfq] and row['supplierName'] == company), None)
            self.tally('purchase_orders', match is None)
            if match is None:
                comparison, comparison_tag = procurement.version('GET', f'/rfqs/{self.rfqs[rfq]}/quotation-comparison')
                offer = next(o for o in comparison['offers'] if o['supplierName'] == company)
                names = {name for name in quantities}
                body = {'quotationId': offer['quotationId'],
                        'items': [{'quotationItemId': line['quotationItemId'], 'orderedQuantity': quantities[line['materialName']]}
                                  for line in offer['items'] if line['materialName'] in names]}
                order_id = procurement.call('POST', f'/rfqs/{self.rfqs[rfq]}/purchase-orders', expected=201,
                                            body=body, tag=comparison_tag)[0]['order']['purchaseOrderId']
            else:
                order_id = match['purchaseOrderId']
            self.orders[rfq] = order_id

    # ---- Shipments and receiving ------------------------------------------------------------
    def deliveries_and_receipts(self):
        supplier_of = {rfq: supplier for rfq, supplier, _ in ORDERS}
        for rfq, receiver_key, shipments in DELIVERIES:
            supplier, receiver = self.s[supplier_of[rfq]], self.s[receiver_key]
            workspace_path = f'/supplier/purchase-orders/{self.orders[rfq]}/deliveries'
            for index, (expected, quantities, target, receipt) in enumerate(shipments):
                workspace, tag = supplier.version('GET', workspace_path)
                existing = sorted(workspace['shipments'], key=lambda row: row['deliveryId'])
                lines = {line['materialName']: line['purchaseOrderItemId'] for line in workspace['lines']}
                created = index >= len(existing)
                if created:
                    require(index == len(existing), 'Showcase shipments are out of sequence.')
                    delivery_id = supplier.version('POST', workspace_path, expected=201, tag=tag, body={
                        'expectedDeliveryDate': self.day(expected),
                        'items': [{'purchaseOrderItemId': lines[m], 'shippedQuantity': q} for m, q in quantities.items()],
                    })[0]['shipment']['deliveryId']
                else:
                    delivery_id = existing[index]['deliveryId']
                self.tally('deliveries', created)
                self.deliveries.setdefault(rfq, delivery_id)
                own = '/supplier/deliveries/' + delivery_id
                shipment, tag = supplier.version('GET', own)
                status = shipment['shipment']['status']
                if status == 'PREPARING' and target != 'PREPARING':
                    shipment, tag = supplier.version('POST', own + '/dispatch', tag=tag)
                    status = shipment['shipment']['status']
                if status == 'DISPATCHED' and target in ('DELIVERED', 'RECEIVED'):
                    shipment, tag = supplier.version('POST', own + '/deliver', tag=tag)
                    status = shipment['shipment']['status']
                require(status == ('DELIVERED' if target == 'RECEIVED' else target), 'A shipment ended in an unexpected state.')
                if target != 'RECEIVED':
                    continue
                path = '/deliveries/' + delivery_id
                for material, (received, accepted, discrepancies) in receipt.items():
                    detail, receipt_tag = receiver.version('GET', path)
                    item = next(row for row in detail['items'] if row['materialName'] == material)
                    created = item['receivedQuantity'] is None
                    if created:
                        receiver.version('POST', f"{path}/items/{item['deliveryItemId']}/receive", tag=receipt_tag, body={
                            'receivedQuantity': received, 'acceptedQuantity': accepted, 'discrepancies': discrepancies})
                    else:
                        require(Decimal(item['acceptedQuantity']) == Decimal(accepted), 'An existing receipt differs.')
                    self.tally('delivery_receipts', created)

    # ---- Messaging, notifications and completion --------------------------------------------
    def conversations(self):
        resolve = {'project': self.projects, 'rfq': self.rfqs, 'order': self.orders, 'delivery': self.deliveries}
        for key, creator, context, (kind, ref), participants, messages in CONVERSATIONS:
            owner = self.s[creator]
            resource = resolve[kind][ref]
            threads = self.pages(owner, '/conversations')
            thread = next((t for t in threads if t['context']['contextType'] == context
                           and t['context']['resourceId'] == resource), None)
            self.tally('conversations', thread is None)
            if thread is None:
                thread = owner.call('POST', '/conversations', expected=201, body={
                    'contextType': context, 'resourceId': resource,
                    'participantIds': [self.s[p].user_id for p in participants]})[0]
            path = '/conversations/' + thread['conversationId']
            history = owner.get(path)
            sent = {(m['senderUserId'], m['content']) for m in history['messages']}
            for index, (sender, text) in enumerate(messages):
                created = (self.s[sender].user_id, text) not in sent
                if created:
                    # A deterministic client id makes a retried send idempotent server-side.
                    client_id = str(uuid.uuid5(NAMESPACE, f'{key}:{index}'))
                    self.s[sender].call('POST', path + '/messages', expected=(200, 201),
                                        body={'content': text, 'clientMessageId': client_id})
                self.tally('messages', created)

    def notifications(self):
        # Mark the older half of buyer inboxes read so the demo shows both states; Supplier inboxes stay unread.
        for key in ('manager', 'procurementOfficer', 'siteEngineer'):
            session = self.s[key]
            rows, cursor = [], None
            while True:
                page = session.get('/notifications?limit=50' + (f'&cursor={cursor}' if cursor else ''))
                rows.extend(page['data'])
                cursor = page.get('nextCursor')
                if not cursor:
                    break
            rows.sort(key=lambda row: row['createdAt'])
            for row in rows[: len(rows) // 2]:
                if not row['isRead']:
                    session.call('POST', f"/notifications/{row['notificationId']}/mark-read", expected=204)
                    self.tally('notifications_marked_read', True)

    def complete_project(self):
        manager = self.s['manager']
        path = '/projects/' + self.projects[HPC]
        project, tag = manager.version('GET', path)
        if project['status'] != 'COMPLETED':
            project, _ = manager.version('POST', path + '/complete', body={'expectedProjectRevision': tag[1:-1]})
            self.tally('project_completions', True)
        require(project['status'] == 'COMPLETED', 'The Harbor Point project did not complete.')

    def run(self):
        steps = [self.catalog, self.suppliers, self.projects_and_members, self.tasks_and_requirements,
                 self.material_requests, self.rfqs_and_quotes, self.purchase_orders, self.deliveries_and_receipts,
                 self.task_statuses, self.conversations, self.complete_project, self.notifications]
        for step in steps:
            step()
            print('PASS: showcase step ' + step.__name__.replace('_', ' ') + '.')


def ensure_private_accounts():
    """Add missing showcase identities to the private, git-ignored fixture without rotating any existing value."""
    path = stack.PRIVATE / 'demo-identity.json'
    fixture = json.loads(path.read_text(encoding='utf-8'))
    accounts = fixture.setdefault('showcaseAccounts', {})
    changed = False
    for key, email in SHOWCASE_ACCOUNTS.items():
        if key not in accounts:
            accounts[key] = {'email': email, 'password': secrets.token_urlsafe(32)}
            changed = True
        require(accounts[key]['email'] == email, 'The private showcase fixture has an unexpected identity.')
    if changed:
        stack.private_file('demo-identity.json', json.dumps(fixture), mounted=True)
    return fixture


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
    require(stack.settings()['BUILDPRO_BIND_ADDRESS'] == '127.0.0.1', 'Use the owned loopback stack for showcase data.')
    stack.check_local_engine()
    stack.health()
    fixture = ensure_private_accounts()
    stack.compose('--profile', 'operations', 'build', 'tools', quiet=True)
    provision_identities()

    roles = {'manager': 'MANAGER', 'siteEngineer': 'SITE_ENGINEER', 'procurementOfficer': 'PROCUREMENT_OFFICER',
             'supplier': 'SUPPLIER', 'siteEngineerLina': 'SITE_ENGINEER', 'siteEngineerOmar': 'SITE_ENGINEER',
             'procurementOfficerRana': 'PROCUREMENT_OFFICER', 'supplierCrestline': 'SUPPLIER',
             'supplierMeridian': 'SUPPLIER', 'supplierHarborview': 'SUPPLIER'}
    identities = {**fixture['graduationAccounts'], **fixture['showcaseAccounts']}
    sessions = {key: Session(identities[key], role) for key, role in roles.items()}
    try:
        seeder = Seeder(sessions, datetime.now(timezone.utc).date())
        seeder.run()
    finally:
        for session in sessions.values():
            try:
                session.logout()
            except AcceptanceFailure:
                pass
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
