#!/usr/bin/env python3
"""A phone for the watch's side of a Bluetooth link, over a virtual radio.

    phone.py <BluetoothBench.dll>                  (python with "pip install bumble")
    phone.py <BluetoothBench.dll> <session.txt>    writes a link down, for the benches without a phone

Bumble (Google, Apache license) has the controller the watch speaks to, the phone's controller and
the phone, none of it written with GlieseOS's: what both would misread in the same way, it does not.
The phone does what the app Gadgetbridge does with a Bangle.js. Exits 0 when every check passes.
"""
import asyncio
import base64
import random
import re
import sys

from bumble import hci
from bumble.controller import Controller
from bumble.core import UUID, AdvertisingData, ProtocolError
from bumble.device import Device, Peer
from bumble.hci import Address
from bumble.host import Host
from bumble.keys import MemoryKeyStore
from bumble.link import LocalLink
from bumble.pairing import PairingConfig, PairingDelegate
from bumble.transport import open_transport

LINE, FROM_PHONE, TO_PHONE = [f'6E40000{n}-B5A3-F393-E0A9-E50E24DCCA9E' for n in (1, 2, 3)]
Can = PairingDelegate.IoCapability
passed = failed = 0


def check(what, good):
    global passed, failed
    passed, failed = passed + bool(good), failed + (not good)
    print(('  ok    ' if good else '  FAIL  ') + what, flush=True)


class Watch:
    """GlieseOS's side, a process whose controller is one of the virtual link's."""

    def __init__(self, link, bench, *more):
        self.link, self.bench, self.more, self.said = link, bench, more, []

    async def start(self, port):
        self.transport = await open_transport(f'tcp-server:127.0.0.1:{port}')
        self.controller = Controller('watch', host_source=self.transport.source, host_sink=self.transport.sink, link=self.link)
        self.process = await asyncio.create_subprocess_exec('dotnet', self.bench, 'link', str(port), *self.more, stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE)
        self.reader = asyncio.create_task(self.read())
        return await self.wait('start')

    async def read(self):
        while line := await self.process.stdout.readline():
            word, _, value = line.decode().rstrip('\n').partition(' ')
            self.said.append((word, value))

    async def wait(self, word, match='', after=0, seconds=8):
        """The first thing said from a place on that starts with a word and holds a text."""
        for _ in range(int(seconds * 100)):
            for said, value in self.said[after:]:
                if said == word and match in value:
                    return value
            await asyncio.sleep(0.01)
        return None

    def now(self):
        return len(self.said)

    def order(self, text):
        self.process.stdin.write((text + '\n').encode('latin-1'))

    async def stop(self):
        self.order('end')
        await self.wait('counts')
        await asyncio.wait_for(self.process.wait(), 5)
        # A virtual controller calls on after it was taken off the link.
        self.controller.le_legacy_advertiser.stop()
        self.link.remove_controller(self.controller)
        await self.transport.close()
        return next((value for word, value in self.said if word == 'counts'), 'nothing')


class Typist(PairingDelegate):
    """Who types on the phone the code the watch shows, or another."""

    def __init__(self, watch, can=Can.DISPLAY_OUTPUT_AND_KEYBOARD_INPUT, wrong=False, wait=0.0):
        super().__init__(can)
        self.watch, self.wrong, self.wait_first, self.after = watch, wrong, wait, watch.now()

    async def get_number(self):
        await asyncio.sleep(self.wait_first)
        for word, value in reversed(self.watch.said[self.after:]):
            if word == 'code' and value != 'none':
                return (int(value) + (1 if self.wrong else 0)) % 1000000
        value = await self.watch.wait('code', after=self.after)
        return (int(value) + (1 if self.wrong else 0)) % 1000000


async def make_phone(link, name='Phone', address='C4:F4:F3:F2:F1:F0'):
    controller = Controller(name, link=link)
    phone = Device(name=name, address=Address(address))
    phone.host = Host()
    phone.host.set_packet_sink(controller)
    controller.host = phone.host
    phone.keystore = MemoryKeyStore()
    await phone.power_on()
    return phone


def pairs_with(phone, delegate, **how):
    phone.pairing_config_factory = lambda connection: PairingConfig(delegate=delegate, **{'sc': True, 'mitm': True, 'bonding': True, **how})


async def refused(awaitable):
    """The error an operation ends with, None when it does not."""
    try:
        await asyncio.wait_for(awaitable, 12)
        return None
    except ProtocolError as error:
        return error.error_code
    except (Exception, asyncio.CancelledError) as error:
        # Bumble cancels what waited on a link that ended.
        return type(error).__name__


async def find(phone):
    """Looks around as the app does, for the line's service, and gives what the first device that has it says."""
    found = asyncio.get_running_loop().create_future()

    def seen(advertisement):
        services = advertisement.data.get(AdvertisingData.COMPLETE_LIST_OF_128_BIT_SERVICE_CLASS_UUIDS) or []
        if UUID(LINE) in services and not found.done():
            found.set_result(advertisement)
    phone.on('advertisement', seen)
    await phone.start_scanning(filter_duplicates=False)
    try:
        return await asyncio.wait_for(found, 5)
    finally:
        await phone.stop_scanning()
        phone.remove_listener('advertisement', seen)


async def line_of(connection):
    """The two ends of the line, found as an app finds them."""
    peer = Peer(connection)
    await peer.discover_services()
    await peer.discover_characteristics()
    for end in (FROM_PHONE, TO_PHONE):
        for characteristic in peer.get_characteristics_by_uuid(UUID(end)):
            await characteristic.discover_descriptors()
    return peer, peer.get_characteristics_by_uuid(UUID(FROM_PHONE))[0], peer.get_characteristics_by_uuid(UUID(TO_PHONE))[0]


async def write_text(peer, end, text, piece=20):
    """Writes as Gadgetbridge does: in pieces, with no answer to each."""
    data = text.encode('latin-1')
    for at in range(0, len(data), piece):
        await peer.write_value(end, data[at:at + piece], with_response=False)


NOTIFY = '\x10GB({"t":"notify","id":1575479849,"src":"Messages","title":"Someone","body":"' + 'A long message. ' * 24 + '"})'


# With accents as Gadgetbridge writes them: by their numbers, or the whole text in base 64 where that is shorter.
FRENCH = '\x10GB({"t":"notify","id":1575479850,"src":"Messages","title":"Zo\\xe9","body":atob("' + base64.b64encode('Où es-tu\xa0? Le dîner est prêt, on t\'a gardé une crêpe.\nÀ tout à l\'heure'.encode('latin-1')).decode() + '")})'
FRENCH_READ = "1575479850|Messages|Zoé|Où es-tu ? Le dîner est prêt, on t'a gardé une crêpe.~À tout à l'heure"


async def usual(link, bench, port):
    print('\nA phone finds the watch, is paired and writes to it, as Gadgetbridge does')
    watch, phone = Watch(link, bench), await make_phone(link)
    check('the watch starts', await watch.start(port) == 'ok')
    seen = await find(phone)
    check('it is found by the service the app looks for, and takes connections', seen.is_connectable)
    # The virtual controller does not send this answer on the virtual air: it is read from it.
    more = AdvertisingData.from_bytes(watch.controller.le_legacy_advertiser.scan_response_data)
    check('its name is in the answer to who asks more', more.get(AdvertisingData.COMPLETE_LOCAL_NAME) == 'Espruino Gliese')
    check('its address is one a device takes for itself, the same at each start', str(seen.address).startswith('C2:1A:2B:3C:4D:5E') and seen.address.is_static)

    pairs_with(phone, Typist(watch))
    connection = await phone.connect(seen.address)
    peer, write, told = await line_of(connection)
    check('it has the three services', [str(service.uuid) for service in peer.services][:2] == [str(UUID.from_16_bits(n)) for n in (0x1800, 0x1801)] or len(peer.services) == 3)
    name = [c for service in peer.services for c in service.characteristics if c.uuid == UUID.from_16_bits(0x2A00)][0]
    check('its name reads without a code', await peer.read_value(name) == b'Espruino Gliese')
    subscription = told.descriptors[0]
    check('to be told asks for a pairing', await refused(peer.write_value(subscription, b'\x01\x00', with_response=True)) == 5)
    check('so does to write', await refused(peer.write_value(write, b'x', with_response=True)) == 5)
    await peer.write_value(write, b'silently\n', with_response=False)

    await connection.pair()
    code = await watch.wait('code')
    check('the watch showed a code of six digits', re.fullmatch('[0-9]{6}', code or '') is not None)
    check('the link is encrypted, by a pairing with a code', bool(connection.is_encrypted) and bool(connection.authenticated))
    check('the watch says so', await watch.wait('state', 'trusted') is not None)
    check('and takes the code away', any(said == ('code', 'none') for said in watch.said))
    check('what was written before is not there', not any(word == 'line' for word, value in watch.said))
    keys = await phone.keystore.get(str(connection.peer_address))
    check('the key was made by the safe pairing, with the code', keys.ltk is not None and keys.ltk.authenticated)

    heard = bytearray()
    await peer.subscribe(told, heard.extend)
    check('messages can be longer', await peer.request_mtu(517) == 247)
    await write_text(peer, write, '\x10setTime(1798682604);E.setTimeZone(1.0);\n')
    await write_text(peer, write, '\x10GB({"t":"is_gps_active"})\n')
    await write_text(peer, write, NOTIFY + '\n')
    check('the time came, whole', await watch.wait('line', '\x10setTime(1798682604);E.setTimeZone(1.0);') is not None)
    check('a notification came, whole', await watch.wait('line', NOTIFY) == NOTIFY)
    await write_text(peer, write, NOTIFY.replace('Someone', 'Another') + '\n', 244)
    check('and one in longer pieces', await watch.wait('line', 'Another') == NOTIFY.replace('Someone', 'Another'))
    check('it is kept, the second in place of the first', (await watch.wait('book', 'Another') or '').startswith('1575479849|Messages|Another|A long message. A long') and not any(word == 'book' and ' / ' in value for word, value in watch.said))
    await write_text(peer, write, FRENCH + '\n')
    check('one with accents is read', (await watch.wait('book', 'Zo') or '').split(' / ')[0] == FRENCH_READ)
    watch.order('dismiss 1575479850')
    for _ in range(200):
        if heard.endswith(b'\n'):
            break
        await asyncio.sleep(0.01)
    check('dismissed on the watch, the phone is told', heard == b'{"t":"notify","id":1575479850,"n":"DISMISS"}\r\n')
    heard.clear()
    at = watch.now()
    await write_text(peer, write, '\x10GB({"t":"notify-","id":1575479849})\n')
    check('taken back by the phone, it goes from the watch', await watch.wait('book', after=at) == '')
    said = '{"t":"notify","id":1575479849,"n":"DISMISS"}' + ' ' * 500
    watch.order('tell ' + said)
    await watch.wait('told', 'yes')
    await asyncio.sleep(0.2)
    check('the phone hears the watch, a text longer than a message', heard == (said + '\r\n').encode())

    print('\nThe same phone leaves and comes back')
    at = watch.now()
    await connection.disconnect()
    check('the watch sees it leave', await watch.wait('state', 'alone', at) is not None)
    check('and is found again', (await find(phone)).address == seen.address)
    connection = await phone.connect(seen.address)
    peer, write, told = await line_of(connection)
    check('nothing is open before the encryption', await refused(peer.write_value(told.descriptors[0], b'\x01\x00', with_response=True)) == 5)
    at = watch.now()
    await connection.encrypt()
    check('it is known, with no code', await watch.wait('state', 'trusted', at) is not None and not any(word == 'code' for word, value in watch.said[at:]))
    await write_text(peer, write, 'back\n')
    check('and writes', await watch.wait('line', 'back', at) == 'back')
    await connection.disconnect()

    print('\nAnother phone, that was not paired')
    other = await make_phone(link, 'Other', 'C5:F4:F3:F2:F1:F1')
    first = phone.keystore.all_keys.copy()
    await find(other)
    connection = await other.connect(seen.address)
    peer, write, told = await line_of(connection)
    check('it can do no more than the first could', await refused(peer.write_value(write, b'x', with_response=True)) == 5)
    pairs_with(other, Typist(watch))
    at = watch.now()
    await connection.pair()
    check('it is paired, with a code of its own', await watch.wait('state', 'trusted', at) is not None and await watch.wait('code', after=at) != code)
    at = watch.now()
    await connection.disconnect()
    await watch.wait('state', 'alone', at)
    phone.keystore.all_keys = first
    await find(phone)
    connection = await phone.connect(seen.address)
    check('and the first is not known any more', await refused(connection.encrypt()) is not None and not connection.is_encrypted)
    counts = await watch.stop()
    check(f'nothing was lost on the way ({counts})', counts.startswith('dropped 0 refused 0 noise 0 lost 0') and counts.endswith('/0'))


async def refusals(link, bench, port):
    watch, phone = Watch(link, bench), await make_phone(link, 'Phone 2', 'C6:F4:F3:F2:F1:F0')
    await watch.start(port)

    async def attempt(what, why, delegate=None, meanwhile=None, **how):
        """A pairing that must not end well, and what the watch says of it."""
        print(f'\n{what}')
        pairs_with(phone, delegate or Typist(watch), **how)
        at = watch.now()
        connection = await phone.connect((await find(phone)).address)
        other = asyncio.create_task(meanwhile(at)) if meanwhile else None
        error = await refused(connection.pair())
        check(f'the phone is told no ({error})', error == why)
        if other:
            await other
        check('the link is not encrypted', not connection.is_encrypted)
        peer, write, told = await line_of(connection)
        check('nothing is open', await refused(peer.write_value(write, b'x', with_response=True)) == 5)
        shown = [value for word, value in watch.said[at:] if word == 'code']
        check('no code stays on the watch', not shown or shown[-1] == 'none')
        check('and the watch trusts nobody', not any(word == 'state' and 'trusted' in value for word, value in watch.said[at:]))
        await connection.disconnect()
        await watch.wait('state', 'alone', at)
        return shown

    shown = await attempt('The older pairing, whose key who listens can find', 3, sc=False)
    check('no code was shown for it', not shown)
    shown = await attempt('A phone that can type nothing: no code would stand between', 3, Typist(watch, Can.NO_OUTPUT_NO_INPUT))
    check('no code was shown for it', not shown)

    # Those two are one short of three failures in a row: a pairing that goes well in between.
    pairs_with(phone, Typist(watch))
    connection = await phone.connect((await find(phone)).address)
    await connection.pair()
    print('\nA phone that is paired in between')
    check('the link is encrypted', bool(connection.is_encrypted))
    known = phone.keystore.all_keys.copy()
    at = watch.now()
    await connection.disconnect()
    await watch.wait('state', 'alone', at)

    shown = await attempt('A wrong code', 4, Typist(watch, wrong=True))
    check('a code was shown', len(shown) == 2)

    async def decline(at):
        await watch.wait('code', after=at)
        watch.order('decline')
    await attempt('Who wears the watch says no', 1, Typist(watch, wait=1.0), decline)

    print('\nThe phone that was paired before still is')
    phone.keystore.all_keys = known
    connection = await phone.connect((await find(phone)).address)
    at = watch.now()
    await connection.encrypt()
    check('it is known', await watch.wait('state', 'trusted', at) is not None)
    at = watch.now()
    await connection.disconnect()
    await watch.wait('state', 'alone', at)

    await attempt('A third failure in a row', 4, Typist(watch, wrong=True))
    shown = await attempt('One more: the watch rests for a minute', 9)
    check('no code was shown for it', not shown)
    print('  ', await watch.stop())


async def restarted(link, bench, port):
    print('\nThe watch restarts, and forgets the phone')
    phone = await make_phone(link, 'Phone 3', 'C7:F4:F3:F2:F1:F0')
    watch = Watch(link, bench)
    await watch.start(port)
    pairs_with(phone, Typist(watch))
    connection = await phone.connect((await find(phone)).address)
    await connection.pair()
    await connection.disconnect()
    await watch.stop()

    watch = Watch(link, bench)
    await watch.start(port + 1000)
    connection = await phone.connect((await find(phone)).address)
    error = await refused(connection.encrypt())
    check(f'the phone is told the key is missing ({error})', error == hci.HCI_PIN_OR_KEY_MISSING_ERROR)
    phone.keystore = MemoryKeyStore()
    pairs_with(phone, Typist(watch))
    if phone.connections:
        await connection.disconnect()
    connection = await phone.connect((await find(phone)).address)
    await connection.pair()
    check('it is paired again with a new code', bool(connection.is_encrypted))
    at = watch.now()
    await connection.disconnect()
    await watch.wait('state', 'alone', at)

    print('\nA phone that does nothing')
    connection = await phone.connect((await find(phone)).address)
    gone = asyncio.get_running_loop().create_future()
    connection.on('disconnection', lambda reason: gone.done() or gone.set_result(reason))
    started = asyncio.get_running_loop().time()
    reason = await asyncio.wait_for(gone, 40)
    took = asyncio.get_running_loop().time() - started
    check(f'the watch ends the link after {took:.0f} s ({reason})', 29 < took < 33)
    check('and can be found again', (await find(phone)) is not None)
    print('  ', await watch.stop())


async def switched(link, bench, port):
    print('\nBluetooth turned off on the watch, with the phone there')
    watch, phone = Watch(link, bench), await make_phone(link, 'Phone 5', 'C9:F4:F3:F2:F1:F0')
    await watch.start(port)
    pairs_with(phone, Typist(watch))
    connection = await phone.connect((await find(phone)).address)
    await connection.pair()
    await watch.wait('state', 'trusted')
    address, at = connection.peer_address, watch.now()
    gone = asyncio.get_running_loop().create_future()
    connection.on('disconnection', lambda reason: gone.done() or gone.set_result(reason))
    watch.order('off')
    check('the phone is let go, by who wears the watch', await asyncio.wait_for(gone, 5) == hci.HCI_REMOTE_USER_TERMINATED_CONNECTION_ERROR)
    await watch.wait('state', 'alone', at)
    seen = await refused(find(phone))
    check(f'and does not find the watch any more ({seen})', seen == 'TimeoutError')
    watch.order('on')
    check('on again, it does', (await find(phone)).address == address)
    connection = await phone.connect(address)
    at = watch.now()
    await connection.encrypt()
    check('and comes back with no code', await watch.wait('state', 'trusted', at) is not None and not any(word == 'code' for word, value in watch.said[at:]))

    print('\nThe phone is forgotten on the watch')
    at = watch.now()
    gone = asyncio.get_running_loop().create_future()
    connection.on('disconnection', lambda reason: gone.done() or gone.set_result(reason))
    watch.order('forget')
    check('it is let go', await asyncio.wait_for(gone, 5) == hci.HCI_REMOTE_USER_TERMINATED_CONNECTION_ERROR)
    await watch.wait('state', 'alone', at)
    connection = await phone.connect((await find(phone)).address)
    error = await refused(connection.encrypt())
    check(f'its key is not known ({error})', error == hci.HCI_PIN_OR_KEY_MISSING_ERROR)
    if phone.connections:
        at = watch.now()
        await connection.disconnect()
        await watch.wait('state', 'alone', at)
    phone.keystore = MemoryKeyStore()
    pairs_with(phone, Typist(watch))
    connection = await phone.connect((await find(phone)).address)
    at = watch.now()
    await connection.pair()
    check('a new code pairs it again', await watch.wait('state', 'trusted', at) is not None and await watch.wait('code', after=at) is not None)
    print('  ', await watch.stop())


async def session(link, bench, port):
    """A link for the benches that have no phone: it is written down, and played again there (LinkSession.cs)."""
    print('\nA link that is written down')
    watch, phone = Watch(link, bench, sys.argv[2]), await make_phone(link, 'Phone 4', 'C8:F4:F3:F2:F1:F0')
    await watch.start(port)
    pairs_with(phone, Typist(watch, wait=4.0))
    connection = await phone.connect((await find(phone)).address)
    peer, write, told = await line_of(connection)
    await refused(peer.write_value(told.descriptors[0], b'\x01\x00', with_response=True))
    await connection.pair()
    check('the phone was paired', await watch.wait('state', 'trusted') is not None)
    await peer.write_value(told.descriptors[0], b'\x01\x00', with_response=True)
    await peer.request_mtu(517)
    await write_text(peer, write, '\x10setTime(1798682604);E.setTimeZone(1.0);\n\x10GB({"t":"is_gps_active"})\n' + NOTIFY + '\n' + FRENCH + '\n', 100)
    check('its lines came', await watch.wait('line', FRENCH) is not None)
    at = watch.now()
    await connection.disconnect()
    await watch.wait('state', 'alone', at)
    connection = await phone.connect((await find(phone)).address)
    at = watch.now()
    await connection.encrypt()
    check('it came back', await watch.wait('state', 'trusted', at) is not None)
    peer, write, told = await line_of(connection)
    await peer.write_value(told.descriptors[0], b'\x01\x00', with_response=True)
    await asyncio.sleep(0.3)
    print('  ', await watch.stop())


async def main(bench):
    link = LocalLink()
    port = random.randrange(20000, 30000)
    for number, scenario in enumerate(SCENARIOS):
        await asyncio.wait_for(scenario(link, bench, port + number), 120)
    print(f'\n{passed} passed, {failed} failed')
    return 1 if failed else 0


SCENARIOS = [session] if len(sys.argv) > 2 else [usual, refusals, restarted, switched]

if __name__ == '__main__':
    sys.exit(asyncio.run(main(sys.argv[1])))
