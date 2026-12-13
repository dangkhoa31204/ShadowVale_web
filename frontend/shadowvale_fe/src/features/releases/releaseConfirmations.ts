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

// Noi dung hop thoai hoi Admin truoc khi duyet mot ban dang cho review.
export function approveConfirmation(draft: VersionRef): ConfirmOptions {
  return {
    title: `Approve content #${draft.version_no}?`,
    description: `“${draft.label}” will move to Publish content. The game keeps the current live version until an Admin publishes it.`,
    action: 'Approve',
  };
}

// Noi dung hop thoai khi Admin muon hoan tac mot lan duyet nham.
// Ban da duyet quay ve hang cho review va khong publish duoc cho toi khi duyet lai.
export function returnToReviewConfirmation(draft: VersionRef): ConfirmOptions {
  return {
    title: `Return #${draft.version_no} to review?`,
    description: `The approval of “${draft.label}” is removed and it goes back to Awaiting review. It cannot be published until it is approved again.`,
    action: 'Return to review',
  };
}
