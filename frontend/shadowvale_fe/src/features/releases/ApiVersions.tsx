import { useEffect, useState, useCallback, useRef } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select';
import { Spinner } from '@/components/ui/spinner';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Textarea } from '@/components/ui/textarea';
import { cn } from '@/lib/utils';
import { useWorkspace } from '../content/workspaceContext';
import { useAuth } from '../../hooks/useAuth';
import { contentApi } from '../content/contentApi';
import { Modal } from '../shared/Modal';
import { useConfirm } from '../shared/confirmContext';
import { approveConfirmation, publishConfirmation, returnToReviewConfirmation } from './releaseConfirmations';
import { BundleSnapshot } from '../content/BundleDetails';
import { ComparisonView, type Change } from '../content/DiffList';
import { collections } from '../content/types';
import { recordIdentity, recordLabel, schemaFields } from '../content/schemaFields';
import { fieldLabel } from '../content/comparisonFields';
import {
  bundledMapLayouts, difficultyFields, hiddenGroupsLabel, jsonObject, readDifficulty,
} from '../content/mapDifficulty';
import type { ContentBundle, ContentRecord } from '../content/types';
import { errorMessage } from '../../services/api/errors';
import { Empty, Icon, PageHeading, Panel, Status, panelTable } from '../shared/ui';
import { dateLabel } from '../shared/format';
// Chuyen trang danh sach.
export function Pager({page,setPage,total}: {page:number;setPage:(n:number)=>void;total:number}) {
  const pages=Math.max(1,Math.ceil(total/20));
  return <div className="flex items-center justify-center gap-4 border-t p-4 text-xs text-muted-foreground"><Button variant="outline" size="sm" disabled={page<=1} onClick={()=>setPage(page-1)}>Previous</Button><span>Page {page} / {pages} · {total} records</span><Button variant="outline" size="sm" disabled={page>=pages} onClick={()=>setPage(page+1)}>Next</Button></div>;
}
// Doi khoa API thanh nhan de doc.
function changeInfo(path: string, bundle: ContentBundle, before: unknown, after: unknown) {
  const parts=path.split('/').slice(1).map(p=>p.replaceAll('~1','/').replaceAll('~0','~'));
  const section=collections.find(c=>c.key===parts[0]);
  let identity=parts[1]||'';
  try {const value=JSON.parse(identity);if(Array.isArray(value))identity=value.join(' · ');} catch { /* Thay doi ca nhom khong co ma ban ghi. */ }
  if (identity === 'knife' && parts[0] === 'weapons') {
    const name = bundle.items.find(item => item.code === 'knife')?.name ?? 'Knife';
    if (parts[2] === 'damage') return { title: `${name} · Damage per hit`, unit: 'HP' };
    if (parts[2] === 'effective_range') return { title: `${name} · Attack range`, unit: 'm' };
    if (parts[2] === 'melee_cooldown_s') return { title: `${name} · Time between attacks`, unit: 's' };
  }
  const field = section ? schemaFields[section.key].find(item => item.key === parts[2]) : undefined;
  if (section) {
    const record = parts.length === 2 ? jsonObject(after ?? before) : undefined;
    const matching = record ?? bundle[section.key]?.find(row => recordIdentity(section.key, row) === identity);
    if (matching) identity = recordLabel(section.key, matching, bundle) || identity;
  }
  const fields = parts.slice(2).map((key, index) => index === 0 && field ? field.label : fieldLabel(key));
  return {
    title: [section?.label || fieldLabel(parts[0]), identity, ...fields].filter(Boolean).join(' · '),
    unit: parts.length === 3 ? field?.unit : undefined,
  };
}
// Kiem tra map co cau hinh do kho.
function hasMapDifficulty(map?: ContentRecord) {
  return Boolean(jsonObject(jsonObject(map?.layout).game_rules).difficulty);
}

// So sanh do kho va bo tri map.
function describeMapDifficultyChanges(previousMaps: ContentRecord[], currentMaps: ContentRecord[]): Change[] {
  const changes: Change[] = [];
  for (const map of currentMaps) {
    const previous = previousMaps.find(row => row.code === map.code);
    if (!hasMapDifficulty(map) && !hasMapDifficulty(previous)) continue;

    const layout = bundledMapLayouts[String(map.code)];
    const before = readDifficulty(previous?.layout, layout?.presets);
    const after = readDifficulty(map.layout, layout?.presets);
    // Ten nhom canh vat theo id.
    const groupName = (id: string) => layout?.groups.find(group => group.id === id)?.name ?? id;
    const path = '/maps/' + String(map.code) + '/layout/game_rules/difficulty';
    const name = String(map.name || map.code);
    // Ghi nhan truong do kho co thay doi.
    const add = (field: string, label: string, previousValue: string | number, currentValue: string | number) => {
      if (previousValue === currentValue) return;
      const key = path + '/' + field;
      changes.push({
        key, path: key, title: name + ' · ' + label, kind: 'Updated',
        before: previousValue, after: currentValue, unit: typeof currentValue === 'number' ? '%' : undefined,
      });
    };
    // The Designer edits one profile per map; compare what the game applies (the active level).
    const was = before.levels[before.active_level], now = after.levels[after.active_level];
    for (const field of Object.keys(difficultyFields) as (keyof typeof difficultyFields)[])
      add(field, difficultyFields[field], was[field], now[field]);
    // Liet ke nhom bi an them hoac hien lai.
    const hiddenNow = now.hidden_groups.filter(id => !was.hidden_groups.includes(id)).map(groupName);
    const shownAgain = was.hidden_groups.filter(id => !now.hidden_groups.includes(id)).map(groupName);
    if (hiddenNow.length || shownAgain.length)
      add('hidden_groups', hiddenGroupsLabel, was.hidden_groups.map(groupName).join(', ') || 'None',
        [hiddenNow.length ? 'Hid ' + hiddenNow.join(', ') : '', shownAgain.length ? 'Showed ' + shownAgain.join(', ') : ''].filter(Boolean).join(' · '));
  }
  return changes;
}

// Tai khac biet va kiem tra revision.
async function loadComparison(afterId:string,beforeId?:string,expectedRevision?:number){
  const [after,diff]=await Promise.all([contentApi.details(afterId),beforeId?contentApi.compare(beforeId,afterId):Promise.resolve(null)]);
  if(expectedRevision!==undefined&&(Number(after.version.revision)!==expectedRevision||diff&&Number(diff.targetRevision)!==expectedRevision))throw new Error('This version changed. Refresh submissions and review it again.');
  const bundle=after.bundle as ContentBundle;
  if(!bundle || typeof bundle!=='object')throw new Error('Content is unavailable for this version. Refresh or ask the designer to save the content again.');
  const differences=diff?.differences||collections.flatMap(c=>(bundle[c.key]||[]).map((row,i)=>({path:'/'+c.key+'/'+String(row.code||row.item_code||i+1),before:null,after:row})));
  // Hien hoi chieu chung voi cac chi so dao.
  const knifePath = '/weapons/["knife"]';
  const ordinaryChanges = differences.flatMap(change => {
    const path = change.path.replace(/^\/(items|weapons)\/knife(?=\/|$)/, '/$1/["knife"]');
    if (path.startsWith('/maps/') && path.split('/').includes('difficulty') || path === knifePath + '/fire_rate') return [];
    if (path === '/items/["knife"]/stats/melee_cooldown_s')
      return [{ ...change, path: knifePath + '/melee_cooldown_s' }];
    if (path === knifePath || path === '/items/["knife"]') {
      const before = jsonObject(change.before), after = jsonObject(change.after);
      if (path === knifePath) return [change];
      const cooldown = [before, after].map(row => jsonObject(row.stats).melee_cooldown_s ?? null);
      if (cooldown[0] !== cooldown[1]) return [change, { path: knifePath + '/melee_cooldown_s', before: cooldown[0], after: cooldown[1] }];
    }
    return [change];
  });
  const includesDifficulty = bundle.maps.some(hasMapDifficulty) ||
    differences.some(change => change.path.startsWith('/maps/') && change.path.split('/').includes('difficulty'));
  const baseline = beforeId && includesDifficulty ? await contentApi.details(beforeId) : undefined;
  if (baseline && diff && Number(baseline.version.revision) !== Number(diff.sourceRevision))
    throw new Error('The baseline version changed. Refresh and review the comparison again.');

  const previousMaps = (baseline?.bundle as ContentBundle | undefined)?.maps ?? [];
  const difficultyChanges = describeMapDifficultyChanges(previousMaps, bundle.maps);
  const changes:Change[]=ordinaryChanges.map((d,i)=>({key:d.path+':'+i,path:d.path,...changeInfo(d.path, bundle, d.before, d.after),kind:d.before===null?'Added':d.after===null?'Removed':'Updated',before:d.before,after:d.after}));
  return {bundle,changes:[...difficultyChanges,...changes],revision:Number(after.version.revision)};
}
// Hien khac biet va bao san sang duyet.
export function ApiCompare({beforeId,afterId,onReady,expectedRevision,compact=false}: {beforeId?:string;afterId:string;onReady?:(ready:boolean)=>void;expectedRevision?:number;compact?:boolean}) {
  const comparison=useQuery({queryKey:['content-compare',afterId,beforeId,expectedRevision],/* Nap du lieu cho truy van cua man hinh. */ queryFn:()=>loadComparison(afterId,beforeId,expectedRevision)});
  const ready=comparison.isSuccess&&!comparison.isFetching;
  useEffect(()=>{onReady?.(ready);},[ready,onReady]);
  if(comparison.error)return <Alert variant="destructive" className="m-6 w-auto"><AlertDescription className="flex items-center justify-between gap-4">{errorMessage(comparison.error)}<Button variant="outline" size="sm" onClick={()=>void comparison.refetch()}>Retry</Button></AlertDescription></Alert>;
  if(!comparison.data)return <div role="status" className="flex items-center justify-center gap-2 p-8 text-sm text-muted-foreground"><Spinner/>Loading version and changes…</div>;
  const result=comparison.data;
  return <ComparisonView summary compact={compact} changes={result.changes} beforeLabel={'Before · '+(beforeId?'Baseline version':'First release')} afterLabel={'After · Version #'+result.bundle.version_no+' · Revision '+result.revision} content={section=><BundleSnapshot bundle={result.bundle} section={section}/>}/>;
}

// Hien mot muc trong hang cho duyet.
function QueueItem({active,onClick,children}:{active:boolean;onClick:()=>void;children:React.ReactNode}){
  return <button onClick={onClick} aria-current={active||undefined} className={cn('grid w-full gap-1 border-b border-l-2 border-l-transparent px-4 py-3 text-left transition-colors last:border-b-0 hover:bg-muted/50',active&&'border-l-primary bg-accent')}>{children}</button>;
}

// Hien danh sach va thao tac duyet.
export function ApiReviewsPage(){
  const {state,execute,busy,reload}=useWorkspace(),ask=useConfirm();
  const [params,setParams]=useSearchParams();
  const [note,setNote]=useState(''),[status,setStatus]=useState(() => params.get('status') === 'archived' ? 'all' : params.get('status') || (params.get('draft')?'all':'in_review'));
  const [search,setSearch]=useState(''),[page,setPage]=useState(1),[error,setError]=useState(''),[ready,setReady]=useState('');
  const [showSubmission, setShowSubmission] = useState(() => params.has('draft'));
  const submissionHeading = useRef<HTMLHeadingElement>(null);
  const queuePane = useRef<HTMLDivElement>(null);
  const detailPane = useRef<HTMLDivElement>(null);
  const all=state.drafts.filter(d=>d.status!=='draft'&&d.status!=='archived');
  const pending=all.filter(d=>d.status==='in_review');
  const submissions=all.filter(d=>(status==='all'||d.status===status)&&('#'+d.version_no+' '+d.label+' '+d.authorName).toLowerCase().includes(search.toLowerCase()))
    .sort((a,b)=>status==='in_review'?(a.submitted_at||a.updatedAt).localeCompare(b.submitted_at||b.updatedAt):b.version_no-a.version_no);
  const visible=submissions.slice((page-1)*20,page*20);
  const draft=visible.find(d=>d.id===params.get('draft'))||visible[0];
  const reviewKey=draft?.id+':'+draft?.revision;
  const reviewReady=useCallback((value:boolean)=>setReady(value?reviewKey:''),[reviewKey]);
  const baseline=draft?.parent_version_id || (state.activeReleaseId!==draft?.id?state.activeReleaseId:undefined);
  // Loc danh sach theo trang thai.
  function chooseStatus(next:string){
    setStatus(next);setPage(1);setNote('');setError('');setShowSubmission(false);
    const p=new URLSearchParams(params);p.delete('draft');p.set('status',next);setParams(p,{replace:true});
  }
  // Chon ban gui duyet can xem.
  function chooseDraft(id:string){
    const p=new URLSearchParams(params);p.set('draft',id);setParams(p,{replace:true});setNote('');setError('');
    setShowSubmission(true);
    if (window.matchMedia('(width < 64rem)').matches) {
      requestAnimationFrame(() => {
        detailPane.current?.scrollIntoView({ block: 'start' });
        submissionHeading.current?.focus({ preventScroll: true });
      });
    }
  }
  // Gui ket qua duyet hoac tra lai.
  async function review(approve:boolean){
    if(!draft)return;
    if(approve&&!await ask(approveConfirmation(draft)))return;
    setError('');
    try{await execute({type:'reviewDraft',id:draft.id,revision:draft.revision,approve,note});setNote('');}catch(e){setError(errorMessage(e));}
  }
  // Hoan tac lan duyet nham: dua ban Approved ve lai hang cho duyet.
  async function returnToReview(target:{id:string;revision:number;version_no:number;label:string}){
    if(!await ask(returnToReviewConfirmation(target)))return;
    setError('');try{await execute({type:'returnToReview',id:target.id,revision:target.revision});}catch(e){setError(errorMessage(e));}
  }
  const valid=!!draft?.validated_at&&!!draft?.bundle_checksum&&!draft?.validation_errors?.length;
  return <div className="sv-page">
    <PageHeading title="Review content" description="Inspect the changes before approving a version for publication." action={<Button variant="outline" disabled={busy} onClick={()=>void reload()}><Icon name="sync"/>Refresh</Button>}/>
    <Tabs value={status} onValueChange={chooseStatus} className="sv-page-tabs">
      <TabsList variant="line" aria-label="Submission status">{([['in_review','Awaiting review',pending.length],['approved','Approved',all.filter(d=>d.status==='approved').length],['rejected','Returned',all.filter(d=>d.status==='rejected').length],['all','All submissions',all.length]] as const).map(([value,label,count])=><TabsTrigger key={value} value={value} className="flex-none">{label}<Badge variant="secondary">{count}</Badge></TabsTrigger>)}</TabsList>
    </Tabs>
    <div className="sv-review-workspace" data-show-submission={!!draft && showSubmission}>
      <div className="sv-review-queue" ref={queuePane} tabIndex={-1}>
        <Panel title="Submission queue" description={submissions.length+' matching versions'}>
          <Field className="border-b px-4 py-3"><FieldLabel htmlFor="review-search">Find submission</FieldLabel><Input id="review-search" type="search" value={search} placeholder="Version, title or author" onChange={e=>{setSearch(e.target.value);setPage(1);setNote('');setError('');}}/></Field>
          <div className="sv-review-queue-items">{visible.map(d=><QueueItem key={d.id} active={draft?.id===d.id} onClick={()=>chooseDraft(d.id)}><div className="flex items-center justify-between gap-2"><span className="font-mono text-xs text-muted-foreground">#{d.version_no}</span><Status value={d.status}/></div><strong className="wrap-anywhere text-sm font-medium">{d.label}</strong><small className="text-xs text-muted-foreground">{d.authorName} · Submitted {dateLabel(d.submitted_at||d.updatedAt)}</small></QueueItem>)}</div>
          {submissions.length>20&&<Pager page={page} setPage={setPage} total={submissions.length}/>}
          {!visible.length&&<Empty title={status==='in_review'&&!search?"No pending submissions":"No matching submissions"} description="Choose another status or adjust your search."/>}
        </Panel>
      </div>
      <div className="sv-review-detail" ref={detailPane}>
        {draft && <Button type="button" variant="ghost" className="mb-2 lg:hidden" onClick={() => {
          setShowSubmission(false);
          requestAnimationFrame(() => (queuePane.current?.querySelector<HTMLElement>('[aria-current="true"]') ?? queuePane.current)?.focus());
        }}>← Back to submissions</Button>}
        <Panel className="overflow-visible">
          {draft ? <>
            <div className="sv-review-heading">
              <div className="min-w-0">
                <span className="sv-eyebrow block">Submission #{draft.version_no}</span>
                <h2 ref={submissionHeading} tabIndex={-1} className="wrap-anywhere">{draft.label}</h2>
                <p className="text-sm text-muted-foreground">{draft.authorName} · Revision {draft.revision}</p>
              </div>
              <Status value={draft.status}/>
            </div>
            <dl className="sv-review-metadata">
              <div><dt className="text-xs text-muted-foreground">Submitted</dt><dd>{dateLabel(draft.submitted_at||draft.updatedAt)}</dd></div>
              <div><dt className="text-xs text-muted-foreground">Compared with</dt><dd>{baseline?'Version #'+(state.drafts.find(d=>d.id===baseline)?.version_no||'—'):'First release · empty baseline'}</dd></div>
              <div><dt className="text-xs text-muted-foreground">Validation</dt><dd className={valid?'text-success':'text-warning'}>{valid?'Passed':'Requires validation'}</dd></div>
            </dl>
            {draft.changelog&&<div className="sv-review-summary"><h3 className="text-sm font-semibold">Designer summary</h3><p className="mt-1 wrap-anywhere whitespace-pre-wrap text-sm text-muted-foreground">{draft.changelog}</p></div>}
            {(!valid||error)&&<div className="grid gap-3 border-b p-6">
              {!valid&&<Alert variant="destructive" role="status"><AlertDescription className="whitespace-pre-wrap">{draft.validation_errors?.join('\n')||'No valid snapshot recorded. The designer must validate this version before it can be approved.'}</AlertDescription></Alert>}
              {error&&<Alert variant="destructive"><AlertDescription className="whitespace-pre-wrap">{error}</AlertDescription></Alert>}
            </div>}
            {draft.status === 'in_review' && <div className="sv-review-actions" role="group" aria-label="Review decision">
              <span role="status" className="text-xs text-muted-foreground">{!valid ? 'Approval requires a validated snapshot.' : ready !== reviewKey ? 'Loading changes for approval…' : 'Ready for review'}</span>
              <div className="flex flex-wrap gap-2">
                <Button variant="outline" disabled={busy || !note.trim()} onClick={() => void review(false)}><Icon name="undo"/>Return to designer</Button>
                <Button disabled={busy || ready !== reviewKey || !valid} onClick={() => void review(true)}><Icon name="check"/>Approve content</Button>
              </div>
            </div>}
            {draft.status === 'in_review' && <details key={draft.id} className="border-b px-5 py-2.5">
              <summary className="w-fit cursor-pointer text-sm font-medium">Feedback to designer</summary>
              <Field className="pt-2">
                <FieldLabel className="sr-only" htmlFor="review-note">Feedback to designer</FieldLabel>
                <Textarea id="review-note" rows={2} maxLength={2000} value={note} onChange={e => setNote(e.target.value)} placeholder="Explain what needs changing. Required when returning a submission." />
              </Field>
            </details>}
            <ApiCompare compact key={draft.id+':'+draft.revision+':'+baseline} beforeId={baseline} afterId={draft.id} expectedRevision={draft.revision} onReady={reviewReady}/>
            {draft.status !== 'in_review' && <div className="grid gap-2 border-t px-5 py-4"><strong className="font-medium">{draft.status === 'approved' ? 'Approved for publication' : 'Review status: ' + draft.status}</strong>{draft.note && <p className="text-sm text-muted-foreground">{draft.note}</p>}{draft.status === 'approved' && <div><Button variant="outline" size="sm" disabled={busy} onClick={() => void returnToReview(draft)}><Icon name="undo"/>Return to review</Button></div>}</div>}
          </> : <Empty title="Select a submission" description="Changes and review actions appear here when a submission is available."/>}
        </Panel>
      </div>
    </div>
  </div>;
}
// Quan ly phat hanh va lich su.
export function ApiReleasesPage({ embedded = false }: { embedded?: boolean }){
  const {state,execute,busy,reload}=useWorkspace(),{user}=useAuth(),ask=useConfirm();
  const admin=user?.role==='admin';
  const active=state.releases.find(r=>r.id===state.activeReleaseId);
  const [tab,setTab]=useState<'versions'|'history'|'compare'>('versions');
  const [search,setSearch]=useState(''),[status,setStatus]=useState('all');
  const [detail,setDetail]=useState(''),[before,setBefore]=useState(''),[after,setAfter]=useState(''),[page,setPage]=useState(1),[historyPage,setHistoryPage]=useState(1);
  const [confirm,setConfirm]=useState<{id:string}|null>(null),[reason,setReason]=useState(''),[error,setError]=useState('');
  const approved=state.drafts.filter(d=>d.status==='approved');
  // Hoan tac lan duyet nham ngay tu hang cho publish.
  async function returnToReview(draft:{id:string;revision:number;version_no:number;label:string}){
    if(!await ask(returnToReviewConfirmation(draft)))return;
    setError('');try{await execute({type:'returnToReview',id:draft.id,revision:draft.revision});}catch(e){setError(errorMessage(e));}
  }
  // Hoi xac nhan roi moi phat hanh ban da duoc duyet.
  async function publish(draft:{id:string;revision:number;version_no:number;label:string}){
    if(!await ask(publishConfirmation(draft,active)))return;
    setError('');try{await execute({type:'publishDraft',id:draft.id,revision:draft.revision});}catch(e){setError(errorMessage(e));}
  }
  // Khoi phuc ban da phat hanh truoc do.
  async function rollback(){if(!confirm||!reason.trim())return;setError('');try{
    await execute({type:'restoreRelease',id:confirm.id,reason});
    setConfirm(null);setReason('');
  }catch(e){setError(errorMessage(e));}}
  // Ca Designer va Admin deu xem duoc cac ban da tung publish (ke ca ban da luu tru); chi Admin moi rollback.
  const filtered=state.releases.filter(r=>(status==='all'||r.status===status)&&('#'+r.version_no+' '+r.label).toLowerCase().includes(search.toLowerCase()));
  // Designer so sanh duoc ban cu da tung publish, nhung khong thay ban nhap da bi xoa (Archived ma chua publish).
  const compareVersions=state.drafts.filter(d=>admin||d.status!=='archived'||!!d.published_at);
  const entries=filtered.slice((page-1)*20,page*20);
  const selected=state.drafts.find(d=>d.id===detail);
  const baseline=selected?.parent_version_id||(state.activeReleaseId!==selected?.id?state.activeReleaseId:undefined);
  const target=state.drafts.find(d=>d.id===confirm?.id);
  // Hien so version tu ID.
  const versionNo=(id:string|null)=>id?'#'+(state.drafts.find(d=>d.id===id)?.version_no||id):'—';
  return <div className="sv-page">
    {!embedded && <PageHeading title={admin?"Publish content":"Content versions"} description={admin?"Publish approved content and see which version the game is using.":"Published content bundles and the version running in the game."} action={<Button variant="outline" disabled={busy} onClick={()=>void reload()}><Icon name="sync"/>Refresh</Button>}/>}
    {embedded && <div className="flex flex-wrap items-center justify-between gap-3"><p className="text-sm text-muted-foreground">Content bundles reviewed and published by Admin.</p><Button variant="outline" disabled={busy} onClick={()=>void reload()}><Icon name="sync"/>Refresh</Button></div>}
    {error&&!confirm&&<Alert variant="destructive"><AlertDescription className="whitespace-pre-wrap">{error}</AlertDescription></Alert>}
    <Panel className="sv-live-release"><div className="flex flex-wrap items-center justify-between gap-4 px-5 py-5 sm:px-6">
      <div className="flex items-center gap-4"><span className="grid size-11 shrink-0 place-items-center rounded-lg bg-primary/10 text-primary"><Icon name="public" className="size-5"/></span><div><span className="sv-eyebrow">LIVE CONTENT BUNDLE</span><h2 className="text-lg font-semibold">{active?'#'+active.version_no+' · '+active.label:"No published content bundle"}</h2><p className="text-sm text-muted-foreground">{active?"Published "+dateLabel(active.publishedAt)+' · '+active.publishedBy:"Publish an approved content bundle to make content available to the game."}</p></div></div>
      {active&&<div className="flex items-center gap-2"><Status value="published"/></div>}
    </div></Panel>
    {admin&&<Panel title="Ready to publish" description="Only approved game content bundles can be published." action={<Badge variant="secondary">{approved.length}</Badge>}>
      {approved.map(d=><div className="flex flex-wrap items-center gap-4 border-b px-6 py-4 last:border-b-0" key={d.id}><span className="font-mono text-xs text-muted-foreground">#{d.version_no}</span><div className="min-w-0 flex-1"><strong className="block text-sm font-medium">{d.label}</strong><small className="text-xs text-muted-foreground">Approved {dateLabel(d.reviewedAt||d.updatedAt)} · {d.reviewedBy||'Admin'}</small></div><div className="flex gap-2"><Button variant="outline" onClick={()=>setDetail(d.id)}>View changes</Button><Button variant="outline" disabled={busy} onClick={()=>void returnToReview(d)}><Icon name="undo"/>Return to review</Button><Button disabled={busy} onClick={()=>void publish(d)}><Icon name="deployed_code"/>Publish content bundle</Button></div></div>)}
      {!approved.length&&<Empty title="No approved content waiting" description="Review a designer submission first. Approved versions will appear here."/>}
    </Panel>}
    <Panel className="sv-release-history">
      <Tabs value={tab} onValueChange={value=>setTab(value as typeof tab)} className="overflow-x-auto border-b px-4">
        <TabsList variant="line" aria-label="Version information" className="h-12">{([['versions','Published content bundles'],...(admin?[['history','Publication history']]:[]),['compare','Compare content versions']] as [typeof tab,string][]).map(([value,label])=><TabsTrigger key={value} value={value} className="flex-none">{label}</TabsTrigger>)}</TabsList>
      </Tabs>
      {tab==='versions'?<>
        <div className="grid grid-cols-2 items-end gap-4 border-b p-5 md:grid-cols-[minmax(220px,2fr)_minmax(160px,1fr)_auto]"><Field className="col-span-2 md:col-span-1"><FieldLabel htmlFor="release-search">Find content version</FieldLabel><Input id="release-search" type="search" value={search} placeholder="Content version number or title" onChange={e=>{setSearch(e.target.value);setPage(1);}}/></Field><Field><FieldLabel htmlFor="release-status">Status</FieldLabel><NativeSelect id="release-status" className="w-full" value={status} onChange={e=>{setStatus(e.target.value);setPage(1);}}><NativeSelectOption value="all">All published content bundles</NativeSelectOption><NativeSelectOption value="published">Live</NativeSelectOption><NativeSelectOption value="archived">Archived</NativeSelectOption></NativeSelect></Field><span className="pb-2 text-xs text-muted-foreground">{filtered.length} versions</span></div>
        <Table className={panelTable}><TableHeader><TableRow><TableHead>Content version</TableHead><TableHead>Status</TableHead><TableHead>Published</TableHead><TableHead>Actions</TableHead></TableRow></TableHeader><TableBody>{entries.map(r=><TableRow key={r.id}><TableCell><div className="font-medium">#{r.version_no} · {r.label}</div><div className="text-xs text-muted-foreground">{r.publishedBy}</div></TableCell><TableCell><Status value={r.status}/></TableCell><TableCell>{dateLabel(r.publishedAt)}</TableCell><TableCell><div className="flex gap-2"><Button variant="outline" size="sm" onClick={()=>setDetail(r.id)}>View changes</Button>{admin&&r.status==='archived'&&<Button variant="outline" size="sm" disabled={busy} onClick={()=>{setError('');setReason('');setConfirm({id:r.id});}}>Rollback</Button>}</div></TableCell></TableRow>)}</TableBody></Table>
        {!entries.length&&<Empty title="No matching versions"/>}{filtered.length>20&&<Pager page={page} setPage={setPage} total={filtered.length}/>}
      </>:tab==='history'?<>
        <div className="border-b px-6 py-4"><h2 className="font-semibold">Publication history</h2><p className="text-xs text-muted-foreground">Recorded publish and rollback decisions</p></div>
        <Table className={panelTable}><TableHeader><TableRow>{['Action','Content version','Previous content version','Reason','Actor','Occurred'].map(h=><TableHead key={h}>{h}</TableHead>)}</TableRow></TableHeader><TableBody>{state.publications.slice((historyPage-1)*20,historyPage*20).map(h=><TableRow key={h.id}><TableCell>{h.action==='publish'?"Publish":"Rollback"}</TableCell><TableCell>{versionNo(h.content_version_id)}</TableCell><TableCell>{versionNo(h.previous_version_id)}</TableCell><TableCell className="max-w-80 whitespace-normal">{h.reason||"—"}</TableCell><TableCell>{h.actor_id}</TableCell><TableCell>{dateLabel(h.occurred_at)}</TableCell></TableRow>)}</TableBody></Table>
        {!state.publications.length&&<Empty title="No publication history"/>}{state.publications.length>20&&<Pager page={historyPage} setPage={setHistoryPage} total={state.publications.length}/>}
      </>:<>
        <div className="border-b px-6 py-4"><h2 className="font-semibold">Compare content versions</h2><p className="text-xs text-muted-foreground">Choose a baseline and a target version.</p></div>
        <div className="grid gap-4 border-b p-6 sm:grid-cols-2">{([['Baseline',before,setBefore],['Target',after,setAfter]] as const).map(([label,value,set])=><Field key={label}><FieldLabel htmlFor={'compare-'+label}>{label}</FieldLabel><NativeSelect id={'compare-'+label} className="w-full" value={value} onChange={e=>set(e.target.value)}><NativeSelectOption value="">Choose content version</NativeSelectOption>{compareVersions.map(d=><NativeSelectOption key={d.id} value={d.id}>#{d.version_no} · {d.label}</NativeSelectOption>)}</NativeSelect></Field>)}</div>
        {before&&after?<ApiCompare key={before+after} beforeId={before} afterId={after}/>:<Empty title="Choose two content versions" description="The comparison shows additions, removals and field changes."/>}
      </>}
    </Panel>
    {selected&&<Modal wide scrollable eyebrow="CONTENT BUNDLE DETAILS" title={'#'+selected.version_no+' · '+selected.label} onClose={()=>setDetail('')}><ApiCompare key={detail+':'+baseline} beforeId={baseline} afterId={detail}/></Modal>}
    {confirm&&<Modal title={'Rollback to #'+target?.version_no+'?'} description={<>{target?.label}<br/>This restores the previously published bundle and archives the current live version.</>} busy={busy} onClose={()=>setConfirm(null)}>
      <form className="grid gap-4" onSubmit={e=>{e.preventDefault();void rollback();}}>
        <Field><FieldLabel htmlFor="release-reason">Rollback reason</FieldLabel><Textarea id="release-reason" disabled={busy} maxLength={500} required rows={3} value={reason} onChange={e=>setReason(e.target.value)} placeholder="Required · why roll back to this version?"/></Field>
        {error&&<Alert variant="destructive"><AlertDescription>{error}</AlertDescription></Alert>}
        <div className="flex justify-end gap-2"><Button type="button" variant="outline" disabled={busy} onClick={()=>setConfirm(null)}>Cancel</Button><Button disabled={busy||!reason.trim()}>{busy&&<Spinner/>}{busy?'Processing…':'Confirm rollback'}</Button></div>
      </form>
    </Modal>}
  </div>;
}
