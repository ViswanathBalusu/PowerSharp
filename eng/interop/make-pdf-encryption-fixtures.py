# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Makes corpus/pdf/encrypted/manifest.json: one small PDF document, encrypted in every way of the standard security handler (T31.05.06, TR-IMP-004).

  python3 make-pdf-encryption-fixtures.py OUT.json

qpdf (https://qpdf.sourceforge.io, on the PATH) encrypts the document in every way that it knows. It has one crypt filter for everything, so the files whose crypt filters differ are written
by this script with the Python package `cryptography`; it shares no code with PowerSharp. Before a file is taken, qpdf opens it with each password and decrypts it, and the parts of the
result have to be those of the document. The passwords are made up and protect nothing.
"""

import base64
import hashlib
import json
import re
import subprocess
import sys
import tempfile
from pathlib import Path

from cryptography.hazmat.decrepit.ciphers.algorithms import ARC4
from cryptography.hazmat.primitives.ciphers import Cipher, algorithms, modes

USER, OWNER = 'user-Test-1', 'owner-Test-2'
PADDING = bytes.fromhex('28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE6453697A')
FILE_ID = bytes(range(16))
PERMISSIONS = -44  # Everything but changes (bits 4 and 6).
CONTENT = b'BT /F1 24 Tf 40 100 Td (Encrypted page) Tj ET\n' * 3
METADATA = (b'<?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"/></x:xmpmeta>'
            b'<?xpacket end="r"?>')
ATTACHMENT = b'Attached text of the test.\r\n'
TITLE = b'The title of the test document'
SIGNATURE = bytes(range(1, 33))
PARTS = {'content': CONTENT, 'title': TITLE, 'metadata': METADATA, 'attachment': ATTACHMENT, 'signature': SIGNATURE}


def objects():
    """The objects of the document: the dictionary with <<<name>>> where a string is, and the data of a stream."""
    return [
        ('<< /Type /Catalog /Pages 2 0 R /Metadata 6 0 R /Names << /EmbeddedFiles << /Names [<<<name>>> 7 0 R] >> >> /AcroForm << /Fields [10 0 R] /SigFlags 1 >> >>', None),
        ('<< /Type /Pages /Kids [3 0 R] /Count 1 >>', None),
        ('<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Contents 4 0 R /Resources << /Font << /F1 9 0 R >> >> >>', None),
        ('<< >>', CONTENT),
        ('<< /Title <<<title>>> >>', None),
        ('<< /Type /Metadata /Subtype /XML >>', METADATA),
        ('<< /Type /Filespec /F <<<name>>> /UF <<<name>>> /EF << /F 8 0 R >> >>', None),
        ('<< /Type /EmbeddedFile >>', ATTACHMENT),
        ('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>', None),
        ('<< /FT /Sig /T <<<name>>> /V 11 0 R >>', None),
        ('<< /Type /Sig /Filter /Test.Filter /SubFilter /test.detached /ByteRange [0 0 0 0] /Contents <' + SIGNATURE.hex() + '> >>', None),
    ]


STRINGS = {'title': TITLE, 'name': b'note.txt'}


def write(encrypt_dictionary=None, string=lambda number, data: data, stream=lambda number, data: (b'', data), file_id=FILE_ID):
    output = bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n')
    offsets = []
    for number, (text, data) in enumerate(objects(), 1):
        offsets.append(len(output))
        body = re.sub(r'<<<(\w+)>>>', lambda match: '<' + string(number, STRINGS[match.group(1)]).hex() + '>', text).encode()
        if data is not None:
            extra, encoded = stream(number, data)
            body = body[:-2] + extra + b'/Length %d >>\nstream\n' % len(encoded) + encoded + b'\nendstream'
        output += b'%d 0 obj\n' % number + body + b'\nendobj\n'
    if encrypt_dictionary:
        offsets.append(len(output))
        output += b'%d 0 obj\n' % len(offsets) + encrypt_dictionary + b'\nendobj\n'
    start = len(output)
    output += b'xref\n0 %d\n0000000000 65535 f \n' % (len(offsets) + 1) + b''.join(b'%010d 00000 n \n' % offset for offset in offsets)
    output += b'trailer\n<< /Size %d /Root 1 0 R /Info 5 0 R /ID [<%s> <%s>]' % (len(offsets) + 1, file_id.hex().encode(), file_id.hex().encode())
    output += (b' /Encrypt %d 0 R' % len(offsets) if encrypt_dictionary else b'') + b' >>\nstartxref\n%d\n%%%%EOF\n' % start
    return bytes(output)


def rc4(key, data):
    return Cipher(ARC4(key), None).encryptor().update(data)


def aes_cbc(key, iv, data, pad=True):
    if pad:
        data += bytes([16 - len(data) % 16]) * (16 - len(data) % 16)
    encryptor = Cipher(algorithms.AES(key), modes.CBC(iv)).encryptor()
    return encryptor.update(data) + encryptor.finalize()


def md5(data):
    return hashlib.md5(data).digest()


def iv(number, salt):
    return md5(b'iv %d ' % number + salt)


def legacy_key():
    """O, U and the file key of revision 4 with 128 bits (ISO 32000-2 algorithms 2, 3 and 5)."""
    key = (OWNER.encode() + PADDING)[:32]
    for _ in range(51):
        key = md5(key)
    owner = (USER.encode() + PADDING)[:32]
    for i in range(20):
        owner = rc4(bytes(b ^ i for b in key), owner)
    key = md5((USER.encode() + PADDING)[:32] + owner + PERMISSIONS.to_bytes(4, 'little', signed=True) + FILE_ID)
    for _ in range(50):
        key = md5(key)
    user = md5(PADDING + FILE_ID)
    for i in range(20):
        user = rc4(bytes(b ^ i for b in key), user)
    return owner, user + bytes(16), key


def hash_2b(password, salt, user=b''):
    """Algorithm 2.B of revision 6."""
    k = hashlib.sha256(password + salt + user).digest()
    i = 0
    while True:
        e = aes_cbc(k[:16], k[16:32], (password + k + user) * 64, pad=False)
        k = getattr(hashlib, ('sha256', 'sha384', 'sha512')[int.from_bytes(e[:16], 'big') % 3])(e).digest()
        i += 1
        if i >= 64 and e[-1] <= i - 32:
            return k[:32]


def modern_entries(key):
    """O, U, OE, UE and Perms of revision 6 (algorithms 8, 9 and 10)."""
    user, owner = USER.encode(), OWNER.encode()
    u = hash_2b(user, b'uservals') + b'uservals' + b'userkeys'
    ue = aes_cbc(hash_2b(user, b'userkeys'), bytes(16), key, pad=False)
    o = hash_2b(owner, b'ownrvals', u) + b'ownrvals' + b'ownrkeys'
    oe = aes_cbc(hash_2b(owner, b'ownrkeys', u), bytes(16), key, pad=False)
    encryptor = Cipher(algorithms.AES(key), modes.ECB()).encryptor()
    perms = encryptor.update(PERMISSIONS.to_bytes(4, 'little', signed=True) + b'\xff' * 4 + b'Tadb' + b'test')
    return '/O <%s> /U <%s> /OE <%s> /UE <%s> /Perms <%s>' % (o.hex(), u.hex(), oe.hex(), ue.hex(), perms.hex())


def with_filters(version, streams, strings, embedded=None, crypt=None):
    """A file whose crypt filters differ. A method is V2, AESV2, AESV3 or Identity; crypt names a stream that has a Crypt filter of its own."""
    if version == 4:
        owner, user, key = legacy_key()
        entries = '/V 4 /R 4 /Length 128 /O <%s> /U <%s>' % (owner.hex(), user.hex())
    else:
        key = hashlib.sha256(b'the file key of the fixture').digest()
        entries = '/V 5 /R 6 /Length 256 ' + modern_entries(key)

    def encrypt(method, number, data, salt):
        if method == 'Identity':
            return data
        if method == 'AESV3':
            return iv(number, salt) + aes_cbc(key, iv(number, salt), data)
        local = md5(key + number.to_bytes(3, 'little') + b'\0\0' + (b'sAlT' if method == 'AESV2' else b''))
        return rc4(local, data) if method == 'V2' else iv(number, salt) + aes_cbc(local, iv(number, salt), data)

    def stream(number, data):
        # The embedded file names its filter, as ISO 32000-2 table 20 lets it; qpdf reads /EFF only in that form.
        own = 'Identity' if crypt == number else embedded if number == 8 else None
        if own:
            return b'/Filter [/Crypt] /DecodeParms [<< /Type /CryptFilterDecodeParms /Name /%s >>] ' % own.encode(), encrypt(own, number, data, b'stream')
        return b'', encrypt(streams, number, data, b'stream')

    named = {m: m for m in (streams, strings, embedded) if m and m != 'Identity'}
    filters = ' '.join('/%s << /Type /CryptFilter /CFM /%s /AuthEvent /DocOpen /Length %d >>' % (m, m, 32 if version == 5 else 16) for m in named)
    entries += ' /Filter /Standard /P %d /CF << %s >> /StmF /%s /StrF /%s' % (PERMISSIONS, filters, streams, strings) + (' /EFF /' + embedded if embedded else '')
    return write(('<< ' + entries + ' >>').encode(), lambda number, data: encrypt(strings, number, data, data), stream)


def run(*arguments):
    result = subprocess.run(['qpdf', *map(str, arguments)], capture_output=True, encoding='utf-8', errors='replace', check=False)
    if result.returncode not in (0, 3):
        raise SystemExit('qpdf ' + ' '.join(map(str, arguments)) + '\n' + result.stderr)
    return result.stdout


def check(path, password):
    """qpdf opens the file with the password and gives the parts of the document."""
    data = json.loads(run('--password=' + password, '--json=2', '--json-stream-data=inline', '--decode-level=generalized', path))
    table = data['qpdf'][1]
    get = lambda reference: table['obj:' + reference]
    catalog = get(table['trailer']['value']['/Root'])['value']
    info = get(table['trailer']['value']['/Info'])['value']
    page = get(get(catalog['/Pages'])['value']['/Kids'][0])['value']
    files = catalog['/Names']['/EmbeddedFiles']['/Names']
    stream = lambda reference: base64.b64decode(get(reference)['stream']['data'])
    signature = get(get(catalog['/AcroForm']['/Fields'][0])['value']['/V'])['value']['/Contents']
    parts = {
        'content': stream(page['/Contents']),
        'title': info['/Title'][2:].encode(),
        'metadata': stream(catalog['/Metadata']),
        'attachment': stream(get(files[1])['value']['/EF']['/F']),
        'signature': bytes.fromhex(signature[2:]) if signature.startswith('b:') else signature[2:].encode(),
    }
    for name, expected in PARTS.items():
        if parts[name] != expected:
            raise SystemExit('%s: qpdf reads another %s with %r: %r' % (path, name, password, parts[name][:80]))


def main(target):
    qpdf_version = run('--version').splitlines()[0]
    files = []
    with tempfile.TemporaryDirectory() as folder:
        plain = Path(folder, 'plain.pdf')
        plain.write_bytes(write())
        check(plain, '')

        def add(name, method, revision, bits, content, user=USER, owner=OWNER, encrypt_metadata=True, producer='qpdf', filters=None, supported=True):
            path = Path(folder, name + '.pdf')
            path.write_bytes(content) if content else None
            for password in {user, owner}:
                check(path, password)
            files.append({
                'name': name, 'producer': producer, 'method': method, 'revision': revision, 'keyBits': bits, 'encryptMetadata': encrypt_metadata,
                **({'cryptFilters': filters} if filters else {}), **({} if supported else {'supported': False}),
                'userPassword': user, 'ownerPassword': owner, 'pdf': base64.b64encode(path.read_bytes()).decode(),
            })

        def qpdf(name, method, revision, bits, *options, user=USER, owner=OWNER, object_streams='disable', **more):
            run('--allow-weak-crypto', '--static-id', '--object-streams=' + object_streams, '--compress-streams=n', '--encrypt', user, owner, bits, *options, '--', plain, Path(folder, name + '.pdf'))
            add(name, method, revision, bits, None, user=user, owner=owner, **more)

        qpdf('rc4-40-r2', 'V2', 2, 40)
        qpdf('rc4-40-r2-empty-user', 'V2', 2, 40, user='')
        qpdf('rc4-128-r3', 'V2', 3, 128, '--use-aes=n')
        qpdf('rc4-128-r3-empty-user', 'V2', 3, 128, '--use-aes=n', user='')
        qpdf('rc4-128-r3-latin-password', 'V2', 3, 128, '--use-aes=n', user='p\u00e4ssw\u00f6rd', owner='\u00f1-owner')
        qpdf('rc4-128-r4', 'V2', 4, 128, '--use-aes=n', '--force-V4')
        qpdf('rc4-128-r4-clear-metadata', 'V2', 4, 128, '--use-aes=n', '--cleartext-metadata', encrypt_metadata=False)
        qpdf('aes-128-r4', 'AESV2', 4, 128, '--use-aes=y')
        qpdf('aes-128-r4-empty-user', 'AESV2', 4, 128, '--use-aes=y', user='')
        qpdf('aes-128-r4-object-streams', 'AESV2', 4, 128, '--use-aes=y', object_streams='generate')
        qpdf('aes-128-r4-clear-metadata', 'AESV2', 4, 128, '--use-aes=y', '--cleartext-metadata', encrypt_metadata=False)
        qpdf('aes-256-r5', 'AESV3', 5, 256, '--force-R5', supported=False)
        qpdf('aes-256-r6', 'AESV3', 6, 256)
        qpdf('aes-256-r6-empty-user', 'AESV3', 6, 256, user='')
        qpdf('aes-256-r6-unicode-password', 'AESV3', 6, 256, user='\u043f\u0430\u0440\u043e\u043b\u044c-1', owner='\u5bc6\u7801-2')
        qpdf('aes-256-r6-object-streams', 'AESV3', 6, 256, object_streams='generate')
        qpdf('aes-256-r6-clear-metadata', 'AESV3', 6, 256, '--cleartext-metadata', encrypt_metadata=False)
        for version, streams, strings, embedded, crypt in [
                (4, 'AESV2', 'Identity', None, None), (4, 'Identity', 'AESV2', None, None), (4, 'V2', 'AESV2', None, None), (4, 'AESV2', 'V2', None, None),
                (4, 'Identity', 'Identity', 'AESV2', None), (4, 'V2', 'V2', 'AESV2', None), (4, 'AESV2', 'AESV2', 'Identity', None), (4, 'AESV2', 'AESV2', None, 6),
                (5, 'AESV3', 'Identity', None, None), (5, 'Identity', 'AESV3', None, None), (5, 'Identity', 'Identity', 'AESV3', None), (5, 'AESV3', 'AESV3', None, 6)]:
            name = 'filters-r%d-streams-%s-strings-%s' % (4 if version == 4 else 6, streams.lower(), strings.lower())
            name += ('-embedded-' + embedded.lower() if embedded else '') + ('-crypt-identity-metadata' if crypt else '')
            filters = {'streams': streams, 'strings': strings, **({'embeddedFiles': embedded} if embedded else {}), **({'metadata': 'Identity'} if crypt else {})}
            add(name, streams, 4 if version == 4 else 6, 128 if version == 4 else 256, with_filters(version, streams, strings, embedded, crypt), producer='script', filters=filters)

    manifest = {
        'schema': 1,
        'group': 'pdf/encrypted',
        'description': 'One small PDF document, encrypted in every way of the standard security handler (T31.05.06, TR-IMP-004). The files are in base64. The passwords are made up and protect nothing.',
        'generator': 'eng/interop/make-pdf-encryption-fixtures.py',
        'license': 'MIT',
        'producers': {
            'qpdf': qpdf_version,
            'script': 'The crypt filters that differ, which qpdf cannot write: written by the generator with the Python package cryptography, and opened with both passwords and decrypted by qpdf.',
        },
        'permissions': PERMISSIONS,
        'parts': {name: {'bytes': len(data), 'sha256': hashlib.sha256(data).hexdigest()} for name, data in PARTS.items()},
        'files': files,
    }
    Path(target).write_text(json.dumps(manifest, indent=2, ensure_ascii=True) + '\n', encoding='utf-8')
    print('%d files' % len(files))


if __name__ == '__main__':
    main(sys.argv[1])
