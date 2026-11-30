"""Build a reusable graduation scenario through the real API on an owned local stack."""
from datetime import datetime, timedelta, timezone
from decimal import Decimal
from http.cookiejar import CookieJar
import json
import re
import subprocess
import sys
from urllib.request import HTTPCookieProcessor
from uuid import uuid4

import stack


class AcceptanceFailure(Exception):
    pass


def require(condition, message):
    if not condition:
        raise AcceptanceFailure(message)


class Session:
    def __init__(self, identity, role, *, web=False):
        self.client = stack.client()
        self.web = web
        self.csrf = None
        self.secret = None
        if web:
            self.client.add_handler(HTTPCookieProcessor(CookieJar()))
            self.csrf = self.get('/auth/csrf')['requestToken']
        login = self.call('POST', '/auth/login' if web else '/auth/mobile/login',
                          body={key: identity[key] for key in ('email', 'password')})
        if web:
            cookies = login[1].get_all('Set-Cookie', [])
            session_cookie = next((cookie for cookie in cookies if cookie.startswith('__Host-buildpro-session=')), '')
            attributes = {part.strip().lower() for part in session_cookie.split(';')[1:]}
            require({'httponly', 'secure', 'path=/'}.issubset(attributes),
                    'The Web session cookie is missing its security attributes.')
            self.csrf = self.get('/auth/csrf')['requestToken']
        else:
            require(not login[1].get('Set-Cookie'), 'Bearer login returned a cookie.')
            self.secret = login[0]['sessionToken']
        user = self.get('/me')['user']
        require(user['roles'] == [role], 'Unexpected role for a synthetic account.')
        self.user_id = user['id']

    def call(self, method, path, *, body=None, tag=None, expected=200, code=None):
        headers = {}
        if self.secret:
            headers['Authorization'] = 'Bearer ' + self.secret
        if self.web and method not in ('GET', 'HEAD'):
            headers['Origin'] = stack.origin()
            headers['X-CSRF-TOKEN'] = self.csrf
        if tag is not None:
            headers['If-Match'] = tag
        status, response_headers, raw = stack.request(
            self.client, '/api/v1' + path, body=body, headers=headers, method=method)
        try:
            data = json.loads(raw) if raw else None
        except (UnicodeDecodeError, json.JSONDecodeError):
            data = None
        error_code = data.get('code') if isinstance(data, dict) else None
        if not isinstance(error_code, str) or not re.fullmatch(r'[A-Z0-9_]{1,80}', error_code):
            error_code = 'NO_CODE'
        # Keep logs free of response bodies, private URLs, session values and headers.
        resource = re.sub(r'[0-9a-f-]{36}', '{id}', path.split('?')[0], flags=re.I)
        statuses = (expected,) if isinstance(expected, int) else expected
        require(status in statuses, f'{method} {resource} returned {status} ({error_code}), expected {expected}.')
        if code is not None:
            require(error_code == code, f'{method} {resource} returned unexpected problem code {error_code}.')
        return data, response_headers

    def get(self, path, **options):
        return self.call('GET', path, **options)[0]

    def version(self, method, path, **options):
        data, headers = self.call(method, path, **options)
        tag = headers.get('ETag', '')
        require(len(tag) > 2 and tag.startswith('"') and tag.endswith('"'), 'Missing strong ETag.')
        return data, tag

    def logout(self):
        self.call('POST', '/auth/logout', expected=204)
        self.get('/me', expected=401)


def supplier_profile(supplier, name):
    profile = supplier.get('/suppliers/me', expected=(200, 404))
    if isinstance(profile, dict) and 'supplierId' in profile:
        return profile
    return supplier.call('POST', '/suppliers/me', body={'companyName': name}, expected=201)[0]


def project_and_task(manager, engineer, procurement, platform, title, today):
    project, project_tag = manager.version('POST', '/projects', body={'name': title}, expected=201)
    path = '/projects/' + project['projectId']
    platform.get(path, expected=403)
    engineer.get(path, expected=404)
    for person in (engineer, procurement):
        manager.call('POST', path + '/members', body={'userId': person.user_id}, expected=201)

    task, _ = manager.version('POST', path + '/tasks', expected=201, body={
        'title': 'Prepare the foundation',
        'assignedToUserId': engineer.user_id,
        'dueDate': (today - timedelta(days=1)).isoformat(),
    })
    task_path = '/tasks/' + task['taskId']
    _, engineer_tag = engineer.version('GET', task_path)
    manager.call('POST', path + '/complete', expected=409, code='PROJECT_HAS_UNFINISHED_TASKS',
                 body={'expectedProjectRevision': project_tag[1:-1]})
    members = manager.get(path + '/members')['data']
    membership = next(member for member in members if member['userId'] == engineer.user_id)
    manager.call('DELETE', path + '/members/' + engineer.user_id, tag=membership['etag'],
                 expected=409, code='PROJECT_MEMBER_ASSIGNED_TASK')
    procurement.call('POST', task_path + '/start', tag=engineer_tag, expected=403)
    return path, task_path, task['taskId'], engineer_tag


def catalog_and_requirements(procurement, engineer, supplier, path, material_name, label):
    category = procurement.call('POST', '/material-categories',
                                body={'name': 'Graduation structural ' + label}, expected=201)[0]
    material, material_tag = procurement.version('POST', '/materials', expected=201, body={
        'materialCategoryId': category['materialCategoryId'], 'name': material_name,
        'defaultUnit': 'bag', 'specification': 'Synthetic foundation material',
    })
    material_id = material['materialId']
    line, tag = engineer.version('POST', path + '/material-requirements', expected=201,
                                 body={'materialId': material_id, 'requiredQuantity': '8'})
    require(line['unit'] == 'bag', 'The Task did not snapshot the Catalog unit.')
    engineer.version('PATCH', '/task-material-requirements/' + line['taskMaterialRequirementId'],
                     tag=tag, body={'requiredQuantity': '8.500'})
    procurement.call('PATCH', '/materials/' + material_id, tag=material_tag, body={'defaultUnit': 'ton'},
                     expected=409, code='MATERIAL_REFERENCED_IMMUTABLE')
    supplier.call('POST', '/suppliers/me/materials', expected=201, body={
        'materialId': material_id, 'supplierProductCode': 'DEMO-' + label,
        'availabilityStatus': 'AVAILABLE', 'productDescription': 'Synthetic quotation-ready stock',
    })
    return material_id


def submit_request(signer, project_path, task_id, material_id, quantity):
    draft, tag = signer.version('POST', project_path + '/material-requests', expected=201,
                                body={'taskId': task_id})
    require(draft['taskId'] == task_id and not draft['items'], 'Unexpected Task link or copied requirements.')
    path = '/material-requests/' + draft['materialRequestId']
    updated, tag = signer.version('POST', path + '/items', expected=201, tag=tag,
                                  body={'materialId': material_id, 'requestedQuantity': quantity})
    submitted, tag = signer.version('POST', path + '/submit', tag=tag)
    require(submitted['status'] == 'PENDING_APPROVAL', 'Material Request was not submitted.')
    signer.call('PATCH', path, body={'taskId': None}, tag=tag, expected=409)
    return path, tag, updated['items'][0]['materialRequestItemId']


def procure(manager, procurement, supplier, outsider, project_path, item_id, supplier_id, deadline):
    rfq, tag = procurement.version('POST', project_path + '/rfqs', expected=201, body={
        'title': 'Foundation material quotation',
        'currencyCode': 'ILS', 'submissionDeadline': deadline,
        'sources': [{'materialRequestItemId': item_id, 'allocatedQuantity': '8'}],
        'supplierIds': [supplier_id],
    })
    rfq_id = rfq['rfqId']
    procurement.version('POST', '/rfqs/' + rfq_id + '/issue', tag=tag)
    supplier_rfq_path = '/supplier/rfqs/' + rfq_id
    invitation = supplier.get(supplier_rfq_path)
    outsider.get(supplier_rfq_path, expected=404)
    quote, quote_tag = supplier.version('POST', supplier_rfq_path + '/quotations', expected=201, body={
        'currencyCode': 'ILS', 'paymentTerms': 'Net 30',
        'items': [{'rfqItemId': invitation['items'][0]['rfqItemId'], 'offeredQuantity': '8',
                   'unitPrice': '12.7500', 'estimatedDeliveryDays': 2}],
    })
    supplier.version('POST', '/supplier/quotations/' + quote['quotationId'] + '/submit', tag=quote_tag)
    comparison, comparison_tag = procurement.version('GET', '/rfqs/' + rfq_id + '/quotation-comparison')
    offer = next(offer for offer in comparison['offers'] if offer['quotationId'] == quote['quotationId'])
    body = {'quotationId': offer['quotationId'],
            'items': [{'quotationItemId': offer['items'][0]['quotationItemId'], 'orderedQuantity': '8'}]}
    manager.call('POST', '/rfqs/' + rfq_id + '/purchase-orders', body=body, tag=comparison_tag, expected=403)
    order = procurement.call('POST', '/rfqs/' + rfq_id + '/purchase-orders', expected=201,
                             body=body, tag=comparison_tag)[0]
    outsider.get('/supplier/purchase-orders/' + order['order']['purchaseOrderId'], expected=404)
    return rfq_id, order


def ship(supplier, engineer, order, day):
    order_id = order['order']['purchaseOrderId']
    item_id = order['items'][0]['purchaseOrderItemId']
    workspace = '/supplier/purchase-orders/' + order_id + '/deliveries'
    for amount in ('3', '5'):
        _, tag = supplier.version('GET', workspace)
        shipment, tag = supplier.version('POST', workspace, expected=201, tag=tag, body={
            'expectedDeliveryDate': day.isoformat(),
            'items': [{'purchaseOrderItemId': item_id, 'shippedQuantity': amount}],
        })
        delivery_id = shipment['shipment']['deliveryId']
        own_path = '/supplier/deliveries/' + delivery_id
        _, tag = supplier.version('POST', own_path + '/dispatch', tag=tag)
        supplier.version('POST', own_path + '/deliver', tag=tag)
        path = '/deliveries/' + delivery_id
        delivery, receipt_tag = engineer.version('GET', path)
        receipt_path = path + '/items/' + delivery['items'][0]['deliveryItemId'] + '/receive'
        terms = {'receivedQuantity': amount, 'acceptedQuantity': amount, 'discrepancies': []}
        receipt, receipt_tag = engineer.version('POST', receipt_path, body=terms, tag=receipt_tag)
        require(Decimal(receipt['items'][0]['acceptedQuantity']) == Decimal(amount),
                'The shipment receipt total changed.')
        engineer.call('POST', receipt_path, body=terms, tag=receipt_tag, expected=409)
    totals = supplier.get(workspace)['lines'][0]
    require(Decimal(totals['acceptedQuantity']) == 8 and Decimal(totals['remainingQuantity']) == 0,
            'The two shipments did not fulfill the order.')


def message_and_verify_inbox(procurement, supplier, outsider, rfq_id, order):
    thread = procurement.call('POST', '/conversations', expected=201, body={
        'contextType': 'RFQ', 'resourceId': rfq_id, 'participantIds': [supplier.user_id],
    })[0]
    path = '/conversations/' + thread['conversationId']
    note = 'Foundation materials received. Thank you.'
    message = procurement.call('POST', path + '/messages', body={'content': note})[0]
    history = supplier.get(path)
    require(any(row['messageId'] == message['messageId'] and row['content'] == note
                for row in history['messages']), 'The participant did not receive the message.')
    outsider.get(path, expected=404)
    notifications = supplier.get('/notifications?isRead=false')['data']
    order_id = order['order']['purchaseOrderId']
    for notification in notifications:
        location = '/notifications/' + notification['notificationId']
        destination = supplier.get(location + '/destination')
        if destination['resourceId'] == order_id:
            before = supplier.get('/notifications/unread-count')['count']
            supplier.call('POST', location + '/mark-read', expected=204)
            require(supplier.get('/notifications/unread-count')['count'] == before - 1,
                    'Marking the notification did not change the unread count.')
            outsider.get(location + '/destination', expected=404)
            return
    raise AcceptanceFailure('The Supplier inbox lacked an authorized Purchase Order notification.')


def run(accounts):
    now = datetime.now(timezone.utc)
    today = now.date()
    deadline = (now + timedelta(days=7)).isoformat(timespec='seconds').replace('+00:00', 'Z')
    label = uuid4().hex[:8]
    title = 'Graduation foundation ' + label

    manager = Session(accounts['manager'], 'MANAGER', web=True)
    engineer = Session(accounts['siteEngineer'], 'SITE_ENGINEER')
    procurement = Session(accounts['procurementOfficer'], 'PROCUREMENT_OFFICER', web=True)
    supplier = Session(accounts['supplier'], 'SUPPLIER')
    outsider = Session(accounts['uninvitedSupplier'], 'SUPPLIER')
    platform = Session(accounts['systemAdministrator'], 'SYSTEM_ADMINISTRATOR')

    profile = supplier_profile(supplier, 'Graduation Supply')
    supplier_profile(outsider, 'Separate Graduation Supply')
    project_path, task_path, task_id, task_tag = project_and_task(manager, engineer, procurement, platform, title, today)
    material_id = catalog_and_requirements(procurement, engineer, supplier, task_path, 'Foundation mix ' + label, label)
    _, task_tag = engineer.version('POST', task_path + '/start', tag=task_tag)
    task, _ = engineer.version('POST', task_path + '/complete', tag=task_tag)
    require(task['status'] == 'COMPLETED' and not task['canOperate'], 'Task completed state is incorrect.')
    print('PASS: Project membership, Task assignment, requirements, lifecycle and guards.')

    request_path, tag, item_id = submit_request(engineer, project_path, task_id, material_id, '8')
    approved, _ = manager.version('POST', request_path + '/approve', tag=tag, body={'comments': 'Ready for procurement.'})
    require(approved['status'] == 'APPROVED', 'The Manager did not approve the request.')
    rfq_id, order = procure(manager, procurement, supplier, outsider, project_path, item_id, profile['supplierId'], deadline)
    _, project_tag = manager.version('GET', project_path)
    completion_body = {'expectedProjectRevision': project_tag[1:-1]}
    manager.call('POST', project_path + '/complete', body=completion_body, expected=409,
                 code='PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS')
    current, unchanged_tag = manager.version('GET', project_path)
    require(current['status'] == 'ACTIVE' and unchanged_tag == project_tag,
            'Rejected Project completion changed its status or revision.')
    ship(supplier, engineer, order, today)
    print('PASS: Supplier Catalog, linked approval, RFQ, quotation, order and two confirmed shipments.')

    message_and_verify_inbox(procurement, supplier, outsider, rfq_id, order)
    pending_task, pending_task_tag = manager.version('POST', project_path + '/tasks', expected=201, body={
        'title': 'Inspect the next foundation pour', 'assignedToUserId': engineer.user_id,
        'dueDate': (today - timedelta(days=1)).isoformat(),
    })
    submit_request(engineer, project_path, pending_task['taskId'], material_id, '2')
    for session, role, key in (
        (manager, 'MANAGER', 'pendingApprovals'), (engineer, 'SITE_ENGINEER', 'overdueTasks'),
        (procurement, 'PROCUREMENT_OFFICER', 'issuedOrders'), (supplier, 'SUPPLIER', 'deliveredShipments'),
    ):
        require(session.get('/dashboard?role=' + role)['counts'][key] > 0,
                'A role dashboard did not show its workflow data.')
    platform.get('/dashboard?role=MANAGER', expected=403)
    require(outsider.get('/dashboard?role=SUPPLIER')['counts']['issuedOrders'] == 0,
            'The separate Supplier saw orders it does not own.')
    manager.call('POST', project_path + '/complete', body=completion_body, expected=409,
                 code='PROJECT_HAS_UNFINISHED_TASKS')
    pending_task_path = '/tasks/' + pending_task['taskId']
    _, pending_task_tag = manager.version('POST', pending_task_path + '/start', tag=pending_task_tag)
    manager.version('POST', pending_task_path + '/complete', tag=pending_task_tag)
    completed, completed_tag = manager.version('POST', project_path + '/complete', body=completion_body)
    require(completed['status'] == 'COMPLETED' and completed_tag != project_tag,
            'Project completion failed after accepted receipts and Task completion.')
    print('PASS: Project completion blocked by open orders and Tasks, then succeeded after both were resolved.')
    for session in (manager, engineer, procurement, supplier, outsider, platform):
        session.logout()
    print('PASS: participant messaging, inbox authorization and read state, four dashboards and session revocation.')
    print('Graduation scenario: ' + title)


def main():
    require(stack.settings()['BUILDPRO_BIND_ADDRESS'] == '127.0.0.1',
            'Use the owned loopback stack for graduation data.')
    stack.check_local_engine()
    stack.health()
    fixture = json.loads((stack.PRIVATE / 'demo-identity.json').read_text(encoding='utf-8'))
    run(fixture['graduationAccounts'])


if __name__ == '__main__':
    try:
        main()
    except AcceptanceFailure as error:
        print('FAIL: ' + str(error), file=sys.stderr)
        sys.exit(1)
    except (OSError, ValueError, LookupError, TypeError, subprocess.SubprocessError):
        print('FAIL: graduation stack or response shape unavailable. Check the sanitized stack status.', file=sys.stderr)
        sys.exit(1)
