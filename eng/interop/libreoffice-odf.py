# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Drives a headless LibreOffice for the OpenDocument interoperability checks (T23.22.03, T23.25.05, T23.21.02).

  python3 libreoffice-odf.py open [--password P] FILE...            loads each file without repair and lists its pages; exit code 1 when one does not load
  python3 libreoffice-odf.py signatures FILE...                     lists the document signatures of each file as LibreOffice judges them; exit code 1 for an invalid one
  python3 libreoffice-odf.py save --as odp|fodp|otp [--password P] [--odf-version N] IN OUT   loads a file and stores it again, encrypted when there is a password

The script starts soffice with a profile of its own in a temporary folder, into which it copies itself as a user script, and soffice runs that script in its own Python. So no Python of
LibreOffice has to be started, which macOS does not allow. Documents are loaded without macros and without links.
"""

import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

FILTERS = {'odp': 'impress8', 'fodp': 'OpenDocument Presentation Flat XML', 'otp': 'impress8_template'}
JOB = 'POWERSHARP_LIBREOFFICE_JOB'
TIMEOUT = 1800
SETTINGS = ('<?xml version="1.0" encoding="UTF-8"?>\n<oor:items xmlns:oor="http://openoffice.org/2001/registry" xmlns:xs="http://www.w3.org/2001/XMLSchema">'
            '<item oor:path="/org.openoffice.Office.Common/Save/ODF"><prop oor:name="DefaultVersion" oor:op="fuse"><value>%d</value></prop></item></oor:items>\n')

lines = []


def print_line(text):
    lines.append(text)


def value(name, content):
    from com.sun.star.beans import PropertyValue
    item = PropertyValue()
    item.Name = name
    item.Value = content
    return item


def url(path):
    import uno
    return uno.systemPathToFileUrl(os.path.abspath(path))


class Office:
    """The LibreOffice that runs the script."""

    def __init__(self, context):
        self.context = context
        self.desktop = self.create('com.sun.star.frame.Desktop')

    def create(self, service, *arguments):
        manager = self.context.ServiceManager
        return manager.createInstanceWithArgumentsAndContext(service, arguments, self.context) if arguments else manager.createInstanceWithContext(service, self.context)

    def load(self, path, password=None):
        # MacroExecutionMode 0: never. RepairPackage false: a damaged package is an error, as it is a question in the user interface.
        properties = [value('Hidden', True), value('ReadOnly', True), value('MacroExecutionMode', 0), value('UpdateDocMode', 0), value('RepairPackage', False)]
        if password is not None:
            properties.append(value('Password', password))
        document = self.desktop.loadComponentFromURL(url(path), '_blank', 0, tuple(properties))
        if document is None:
            raise RuntimeError('LibreOffice did not load the file')
        if not document.supportsService('com.sun.star.presentation.PresentationDocument'):
            document.close(True)
            raise RuntimeError('LibreOffice did not take the file for a presentation')
        return document


def open_files(office, arguments):
    failures = 0
    for path in arguments.files:
        try:
            document = office.load(path, arguments.password)
            pages = document.DrawPages
            shapes = sum(pages.getByIndex(i).Count for i in range(pages.Count))
            print_line('ok      ' + os.path.basename(path) + ': ' + str(pages.Count) + ' slides, ' + str(shapes) + ' shapes, ' + str(document.MasterPages.Count) + ' master pages')
            document.close(True)
        except Exception as error:
            failures += 1
            print_line('FAILED  ' + os.path.basename(path) + ': ' + (getattr(error, 'Message', '') or str(error)))
    return failures


def signatures(office, arguments):
    import uno
    failures = 0
    for path in arguments.files:
        factory = office.create('com.sun.star.embed.StorageFactory')
        # As a plain archive: the storage of a document hides META-INF.
        form = uno.Any('[]com.sun.star.beans.PropertyValue', (value('StorageFormat', 'ZipFormat'),))
        storage = uno.invoke(factory, 'createInstanceWithArguments', ((url(path), 1, form),))
        reader = office.create('com.sun.star.security.DocumentDigitalSignatures', arguments.version, True)
        found = reader.verifyDocumentContentSignatures(storage, None)
        for item in found:
            failures += 0 if item.SignatureIsValid else 1
            print_line(('valid   ' if item.SignatureIsValid else 'INVALID ') + os.path.basename(path) + ': ' + (item.Signer.SubjectName if item.Signer else 'no certificate')
                  + ', ' + '-'.join(str(part) for part in (item.SignatureDate, item.SignatureTime))
                  + ', certificate status ' + str(item.CertificateStatus) + ', partial ' + str(getattr(item, 'PartialDocumentSignature', None)))
        if not found:
            failures += 1
            print_line('FAILED  ' + os.path.basename(path) + ': no signature')
    return failures


def save(office, arguments):
    document = office.load(arguments.source, None)
    properties = [value('FilterName', FILTERS[arguments.format]), value('Overwrite', True)]
    if arguments.password is not None:
        properties.append(value('Password', arguments.password))
    document.storeToURL(url(arguments.target), tuple(properties))
    document.close(True)
    return 0


def parse(arguments):
    parser = argparse.ArgumentParser(prog='libreoffice-odf.py')
    parser.add_argument('--soffice', default=os.environ.get('SOFFICE', 'soffice'))
    commands = parser.add_subparsers(required=True)
    opening = commands.add_parser('open')
    opening.add_argument('--password')
    opening.add_argument('files', nargs='+')
    opening.set_defaults(run=open_files)
    checking = commands.add_parser('signatures')
    checking.add_argument('--version', default='1.3')
    checking.add_argument('files', nargs='+')
    checking.set_defaults(run=signatures)
    storing = commands.add_parser('save')
    storing.add_argument('--as', dest='format', choices=sorted(FILTERS), required=True)
    storing.add_argument('--password')
    storing.add_argument('--odf-version', type=int, help='the value of ODFDefaultVersion in the options of LibreOffice, such as 2 for ODF 1.0/1.1 and 4 for ODF 1.2')
    storing.add_argument('source')
    storing.add_argument('target')
    storing.set_defaults(run=save)
    return parser.parse_args(arguments)


def powersharp(*_):
    """Runs the job in LibreOffice and ends LibreOffice."""
    folder = Path(os.environ[JOB])
    context = XSCRIPTCONTEXT.getComponentContext()  # noqa: F821, LibreOffice defines it for a user script.
    failures = 1
    try:
        job = json.loads((folder / 'job.json').read_text('utf-8'))
        os.chdir(job['folder'])
        arguments = parse(job['arguments'])
        failures = arguments.run(Office(context), arguments)
    except (Exception, SystemExit) as error:
        print_line('FAILED  ' + (getattr(error, 'Message', '') or repr(error)))
    (folder / 'result.json').write_text(json.dumps({'lines': lines, 'failures': failures}), 'utf-8')
    context.ServiceManager.createInstanceWithContext('com.sun.star.frame.Desktop', context).terminate()


g_exportedScripts = (powersharp,)


def main():
    arguments = parse(sys.argv[1:])
    folder = Path(tempfile.mkdtemp(prefix='powersharp-lo-'))
    try:
        scripts = folder / 'profile' / 'user' / 'Scripts' / 'python'
        scripts.mkdir(parents=True)
        shutil.copy(__file__, scripts / 'powersharp_odf.py')
        if getattr(arguments, 'odf_version', None) is not None:
            (folder / 'profile' / 'user' / 'registrymodifications.xcu').write_text(SETTINGS % arguments.odf_version, 'utf-8')
        # Certificates come from a store of its own as well, and not from the one of a browser on the machine.
        certificates = folder / 'certificates'
        certificates.mkdir()
        (folder / 'job.json').write_text(json.dumps({'folder': os.getcwd(), 'arguments': sys.argv[1:]}), 'utf-8')
        subprocess.run(
            [arguments.soffice, '-env:UserInstallation=' + (folder / 'profile').as_uri(), '--headless', '--norestore', '--nologo', '--nodefault',
             'vnd.sun.star.script:powersharp_odf.py$powersharp?language=Python&location=user'],
            env={'MOZILLA_CERTIFICATE_FOLDER': 'sql:' + str(certificates), **os.environ, JOB: str(folder)}, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=TIMEOUT, check=False)
        result = folder / 'result.json'
        if not result.exists():
            print('LibreOffice did not run the script.')
            return 2
        answer = json.loads(result.read_text('utf-8'))
        print('\n'.join(answer['lines']))
        return 1 if answer['failures'] else 0
    finally:
        shutil.rmtree(folder, ignore_errors=True)


if __name__ == '__main__':
    sys.exit(main())
