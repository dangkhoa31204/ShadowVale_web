import type { ConfirmOptions } from '../shared/confirmContext';

type VersionRef = { version_no: number; label: string };

// Noi dung hop thoai hoi Admin truoc khi publish mot ban da duyet.
// Neu dang co ban live thi bao ro ban do se bi luu tru va game se chuyen sang ban moi.
export function publishConfirmation(draft: VersionRef, live?: VersionRef): ConfirmOptions {
  const replaces = live ? ` Live version #${live.version_no} · ${live.label} will be archived.` : '';
  return {
    title: `Publish content bundle #${draft.version_no}?`,
    description: `“${draft.label}” will become the content the game downloads.${replaces} You can roll back later from the version list.`,
    action: 'Publish',
  };
}
