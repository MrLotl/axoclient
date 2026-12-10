import { zipSync } from 'fflate';
import { BridgeError } from '../bridge/bridge';
import type { FileRef } from '../types';
import { upload } from './files';

const maxUploadBytes = 200 * 1024 * 1024;

export const isImportArchive = (file: File) => /\.(mrpack|zip)$/i.test(file.name);

export async function uploadImportDrop(files: File[], directories: FileSystemDirectoryEntry[]): Promise<FileRef> {
  const file = files[0] ?? await archiveFolder(directories[0]!);
  if (file.size > maxUploadBytes) {
    throw new BridgeError({ code: 'errors.fileTooLarge' });
  }
  return upload(file);
}

async function archiveFolder(folder: FileSystemDirectoryEntry): Promise<File> {
  const entries: Record<string, Uint8Array> = Object.create(null);
  let bytes = 0;
  let count = 0;

  async function add(entry: FileSystemEntry, path: string): Promise<void> {
    if (++count > 200_000) {
      throw new BridgeError({ code: 'import.tooLarge' });
    }
    if (entry.isDirectory) {
      const reader = (entry as FileSystemDirectoryEntry).createReader();
      while (true) {
        const batch = await new Promise<FileSystemEntry[]>((resolve, reject) => reader.readEntries(resolve, reject));
        if (!batch.length) {
          break;
        }
        for (const child of batch) await add(child, `${path}${entry.name}/`);
      }
    } else {
      const file = await new Promise<File>((resolve, reject) => (entry as FileSystemFileEntry).file(resolve, reject));
      bytes += file.size;
      if (bytes > maxUploadBytes) {
        throw new BridgeError({ code: 'errors.fileTooLarge' });
      }
      entries[`${path}${entry.name}`] = new Uint8Array(await file.arrayBuffer());
    }
  }

  await add(folder, '');
  if (!Object.keys(entries).length) {
    throw new BridgeError({ code: 'import.noInstances' });
  }
  return new File([zipSync(entries, { level: 0 }).buffer as ArrayBuffer], `${folder.name}.zip`, { type: 'application/zip' });
}
