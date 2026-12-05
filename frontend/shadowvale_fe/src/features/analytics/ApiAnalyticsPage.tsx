import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select';
import { Spinner } from '@/components/ui/spinner';
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { cn } from '@/lib/utils';
import { analyticsApi, type AnalyticsFilters } from './analyticsApi';
import { SolverConfigurations } from './SolverConfigurations';
import { contentApi } from '../content/contentApi';
import { errorMessage } from '../../services/api/errors';
import type { HeatmapDto, AiComparisonRowDto } from '../../services/api/contracts';
import { Empty, Icon, PageHeading, Panel } from '../shared/ui';
import { NumericControl } from '../shared/NumericControl';
import { ComparisonPanel, GameplayPanels, MetricsTable, ScalabilityTable } from './AnalyticsDashboardPanels';
import { eventsExportAllowed, exportDatasets, familyNames, mapNames, maxEventExportDays, num, type ExportDataset } from './analyticsPresentation';
import { useAuth } from '../../hooks/useAuth';
import { can } from '../auth/access';
import { SolverLatencyScatter } from './TelemetryCharts';
import { mapImage } from './mapImages';
type Gameplay=Awaited<ReturnType<typeof analyticsApi.gameplay>>;
type Data={gameplay?:Gameplay;heatmap?:HeatmapDto;comparison?:AiComparisonRowDto[]};
// Chuan hoa toa do Y cua API thanh Z cua Unity.
function heatmapShape(data: HeatmapDto) {
  const nodes = data.map?.nodes.map(node => ({
    x: Number(node.x), z: Number(node.z), cover: node.cover, escape: node.escape,
  })) ?? [];
  const cells = data.cells.map(cell => ({ x: Number(cell.x), z: Number(cell.y), count: Number(cell.count) }));
  return { nodes, size: Number(data.cellSize), cells, max: Math.max(1, ...cells.map(cell => cell.count)) };
}
// Ve o su kien tren anh va so do map.
function HeatmapMap({data}:{data:HeatmapDto}){
  const {nodes,size,cells,max}=heatmapShape(data);
  if(!cells.length&&!nodes.length)return <Empty title="No spatial events"/>;
  // Can khung theo anh map, luoi va so do di chuyen.
  const image=mapImage(data.mapCode);
  const xs=[...cells.flatMap(c=>[c.x,c.x+size]),...nodes.map(n=>n.x)],zs=[...cells.flatMap(c=>[c.z,c.z+size]),...nodes.map(n=>n.z)];
  const pad=image?0:size;
  const minX=Math.min(...xs,...(image?[image.minX]:[]))-pad,maxX=Math.max(...xs,...(image?[image.maxX]:[]))+pad;
  const minZ=Math.min(...zs,...(image?[image.minZ]:[]))-pad,maxZ=Math.max(...zs,...(image?[image.maxZ]:[]))+pad;
  const width=Math.max(size,maxX-minX),height=Math.max(size,maxZ-minZ);
  const dot=Math.max(width,height)/320;
  const edges=data.map?.edges.map(e=>[Number(e[0]),Number(e[1])]).filter(([a,b])=>nodes[a]&&nodes[b])??[];
  // Dung net trang de noi bat tren nen anh.
  const line=image?'#fff':'var(--muted-foreground)';
  // Giu ty le ban do theo khung hien thi.
  return <svg role="img" aria-label={"Difficulty heatmap for "+data.mapCode} viewBox={`${minX} ${-minZ-height} ${width} ${height}`} style={{aspectRatio:`${width} / ${height}`}} className="mx-auto block max-h-[calc(100vh-8rem)] w-full rounded-lg bg-muted">
    {image&&<image href={image.url} x={image.minX} y={-image.maxZ} width={image.maxX-image.minX} height={image.maxZ-image.minZ} preserveAspectRatio="none"/>}
    {edges.length>0&&<path d={edges.map(([a,b])=>`M${nodes[a].x} ${-nodes[a].z}L${nodes[b].x} ${-nodes[b].z}`).join('')} fill="none" stroke={line} strokeOpacity={image?0.12:0.3} strokeWidth={1} vectorEffect="non-scaling-stroke"/>}
    {nodes.filter(n=>n.cover).map((n,i)=><circle key={'c'+i} cx={n.x} cy={-n.z} r={dot} fill={line} fillOpacity={image?0.7:0.55}/>)}
    {cells.map(c => <rect key={c.x+':'+c.z} x={c.x} y={-c.z-size} width={size} height={size} fill="var(--chart-3)" fillOpacity={0.35+0.6*c.count/max} stroke="#fff" strokeOpacity={0.6} strokeWidth={0.5} vectorEffect="non-scaling-stroke"><title>X {c.x}, Z {c.z}: {c.count} events</title></rect>)}
    {nodes.filter(n=>n.escape).map((n,i)=><circle key={'e'+i} cx={n.x} cy={-n.z} r={dot*2.2} fill="none" stroke={image?'#fff':'var(--foreground)'} strokeWidth={1.5} vectorEffect="non-scaling-stroke"><title>Exit · X {num(n.x)}, Z {num(n.z)}</title></circle>)}
  </svg>;
}
// Hien chu giai va cac diem nhieu su kien.
function HeatmapDetails({data}:{data:HeatmapDto}){
  const {nodes,size,cells,max}=heatmapShape(data);
  const total=cells.reduce((sum,c)=>sum+c.count,0);
  const hotspots=[...cells].sort((a,b)=>b.count-a.count).slice(0,10);
  const stats:[string,string,string][]=[
    ['Map',mapNames[data.mapCode]??data.mapCode,data.mapCode],
    ['Events',num(total),data.eventTypes.includes('player_death')?'Player deaths':'Player spotted'],
    ['Active cells',num(cells.length),size+' m grid'],
  ];
  return <>
    <dl className="grid grid-cols-3 gap-3 rounded-xl border bg-card p-4">
      {stats.map(([label,value,note])=><div key={label} className="min-w-0"><dt className="text-xs text-muted-foreground">{label}</dt><dd className="truncate text-xl font-semibold tabular-nums">{value}</dd><dd className="truncate text-xs text-muted-foreground">{note}</dd></div>)}
    </dl>
    <section className="grid gap-2 rounded-xl border bg-card p-4 text-xs text-muted-foreground" aria-label="Legend">
      <h3 className="text-sm font-semibold text-foreground">Legend</h3>
      <span className="flex items-center gap-2">Fewer<span className="h-2 w-24 rounded-sm bg-linear-to-r from-chart-3/35 to-chart-3/95"/>{max} events per cell</span>
      {nodes.length>0&&<>
        <span className="flex items-center gap-2"><span className="h-px w-4 bg-muted-foreground/60"/>Walkable path</span>
        <span className="flex items-center gap-2"><span className="size-1.5 rounded-full bg-muted-foreground"/>Cover</span>
        <span className="flex items-center gap-2"><span className="size-2.5 rounded-full border-[1.5px] border-foreground"/>Exit</span>
      </>}
      <span>X increases right · Z increases up · {size} m cells</span>
      {!nodes.length&&<span>The published content has no navigation graph for this map, so cells are shown without the map.</span>}
    </section>
    <section className="grid gap-2 rounded-xl border bg-card p-4 text-sm" aria-label="Highest event counts">
      <h3 className="font-semibold">Highest event counts</h3>
      {cells.length?<MetricsTable headers={['World X', 'World Z', 'Events']} rows={hotspots.map(cell => [num(cell.x), num(cell.z), num(cell.count)])}/>
      :<p className="text-muted-foreground">No events of this type in the selected range.</p>}
    </section>
  </>;
}
// Tai CSV theo dung bo loc dang xem, de doi chieu so lieu dashboard voi tung phien.
function ExportCsv({query,validDates}:{query:AnalyticsFilters;validDates:boolean}){
  const [dataset,setDataset]=useState<ExportDataset>('coordination-results'),[busy,setBusy]=useState(false),[error,setError]=useState('');
  const eventsBlocked=dataset==='events'&&!eventsExportAllowed(query.from,query.to);
  // Tai file ve may qua lien ket tam.
  const download=async()=>{
    setBusy(true);setError('');
    try{
      const {blob,fileName}=await analyticsApi.exportCsv(dataset,query);
      const url=URL.createObjectURL(blob),link=document.createElement('a');
      link.href=url;link.download=fileName;document.body.append(link);link.click();link.remove();
      setTimeout(()=>URL.revokeObjectURL(url),1000);
    }catch(e){setError(errorMessage(e));}
    finally{setBusy(false);}
  };
  return <div className="flex flex-wrap items-end gap-3 border-t pt-3">
    <Field className="min-w-56 flex-1 sm:flex-none"><FieldLabel htmlFor="an-export">Export CSV</FieldLabel><NativeSelect id="an-export" className="w-full" value={dataset} onChange={e=>setDataset(e.target.value as ExportDataset)}>{exportDatasets.map(([id,label])=><NativeSelectOption key={id} value={id}>{label}</NativeSelectOption>)}</NativeSelect></Field>
    <Button variant="outline" disabled={busy||!validDates||eventsBlocked} onClick={()=>void download()}>{busy?<Spinner/>:<Icon name="download"/>}Download CSV</Button>
    <p className="w-full text-xs text-muted-foreground">Uses the filters above. Each row carries its session ID, so a single session can be checked against the dashboard.</p>
    {eventsBlocked&&<p role="status" className="w-full text-xs text-destructive">Events can be exported for at most {maxEventExportDays} days at a time.</p>}
    {error&&<Alert variant="destructive" className="w-full"><AlertDescription>{error}</AlertDescription></Alert>}
  </div>;
}
// Dinh dang ngay theo mui gio local.
const localDay=(d:Date)=>`${d.getFullYear()}-${String(d.getMonth()+1).padStart(2,'0')}-${String(d.getDate()).padStart(2,'0')}`;
const tabs=[['gameplay','Gameplay'],['heatmap','Difficulty heatmap'],['comparison','AI comparison'],['solvers','Solver configurations']] as const;
type Tab=typeof tabs[number][0];
// Hien dashboard va bo loc telemetry.
export function ApiAnalyticsPage(){
  const [tab,setTab]=useState<Tab>('gameplay'),[from,setFrom]=useState(()=>localDay(new Date(Date.now()-7*86400000))),[to,setTo]=useState(()=>localDay(new Date())),[source,setSource]=useState<'human'|'replay'>('human');
  const [version,setVersion]=useState(''),[map,setMap]=useState(''),[family,setFamily]=useState(''),[solver,setSolver]=useState(''),[group,setGroup]=useState('family');
  const [cell,setCell]=useState(5),[cellError,setCellError]=useState(''),[event,setEvent]=useState('player_death');
  const {user}=useAuth(),canExport=!!user&&can(user.role,'exportAnalytics');
  const enums=useQuery({queryKey:['enums'],queryFn:contentApi.enums,staleTime:Infinity});
  // Bo loc chi liet ke cac ban tung phat hanh.
  const versions=useQuery({queryKey:['analytics-content-versions'],queryFn:({signal})=>analyticsApi.contentVersions(signal)});
  const solvers=useQuery({queryKey:['solver-configurations'],/* Nap du lieu cho truy van cua man hinh. */ queryFn:({signal})=>analyticsApi.solvers(signal)});
  const start=new Date(from+'T00:00:00'),end=new Date(to+'T23:59:59.999');
  const validDates=Number.isFinite(start.getTime())&&Number.isFinite(end.getTime())&&end>=start&&(end.getTime()-start.getTime())<=366*86400000;
  const query:AnalyticsFilters={source,from:validDates?start.toISOString():'',to:validDates?end.toISOString():'',...(version?{contentVersionId:version}:{}),...(map.trim()?{mapCode:map.trim()}:{}),...(family?{family}:{}),...(solver?{solverConfigurationId:solver}:{})};
  const needsInput=tab==='heatmap'&&!map.trim();
  const extra=tab==='heatmap'?{cell,event}:tab==='comparison'?{group}:{};
  const canLoadAnalytics = tab !== 'solvers' && validDates && !needsInput && !(tab === 'heatmap' && cellError);
  const analytics=useQuery({
    queryKey:['analytics',tab,query,extra],
    enabled: canLoadAnalytics,
    // Nap du lieu cho truy van cua man hinh.
    queryFn:async({signal}):Promise<Data>=>{
      if(tab==='gameplay')return {gameplay:await analyticsApi.gameplay(query,signal)};
      if(tab==='heatmap')return {heatmap:await analyticsApi.heatmap(query,cell,[event],signal)};
      return {comparison:await analyticsApi.comparison(query,group,signal)};
    },
    // Giu so lieu cu cua tab trong luc tai bo loc moi.
    placeholderData:(previous,previousQuery)=>previousQuery?.queryKey[1]===tab?previous:undefined,
  });
  const [showScalability, setShowScalability] = useState(false);
  const scalability = useQuery({
    queryKey: ['analytics', 'scalability', query],
    enabled: tab === 'comparison' && validDates && showScalability,
    // Nap du lieu cho truy van cua man hinh.
    queryFn: ({ signal }) => analyticsApi.scalability(query, signal),
  });
  const data=analytics.data;
  return <div className="sv-page sv-analytics-page"><PageHeading title="Telemetry analytics" description="Gameplay progression, difficulty and enemy AI performance." action={<Button variant="outline" disabled={analytics.isFetching || versions.isFetching} onClick={() => { void versions.refetch(); void solvers.refetch(); if (canLoadAnalytics) void analytics.refetch(); }}>Refresh</Button>} />
    <Tabs value={tab} onValueChange={value=>setTab(value as Tab)} className="sv-page-tabs">
      <TabsList variant="line" aria-label="Analytics views">{tabs.map(([id,label])=><TabsTrigger key={id} value={id} className="flex-none">{label}</TabsTrigger>)}</TabsList>
    </Tabs>
    {tab==='solvers'?<SolverConfigurations enums={enums.data}/>:<>
      <section className="sv-analytics-filters" aria-label="Analytics filters">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="flex items-center gap-2 text-sm font-semibold"><Icon name="list_alt" /> Filters</h2>
          <span role="status" className="text-xs text-muted-foreground">{analytics.isFetching ? 'Updating analytics…' : analytics.dataUpdatedAt ? 'Updated ' + new Date(analytics.dataUpdatedAt).toLocaleString() : ''}</span>
        </div>
        <div className="sv-analytics-filter-grid">
        <Field><FieldLabel htmlFor="an-source">Source</FieldLabel><NativeSelect id="an-source" aria-describedby="an-source-description" className="w-full" value={source} onChange={e=>setSource(e.target.value as 'human'|'replay')}><NativeSelectOption value="human">Human gameplay</NativeSelectOption><NativeSelectOption value="replay">Automated replay</NativeSelectOption></NativeSelect><p id="an-source-description" className="text-xs text-muted-foreground">Human gameplay includes playtests in Unity Editor.</p></Field>
        <Field><FieldLabel htmlFor="an-from">From</FieldLabel><Input id="an-from" type="date" value={from} onChange={e=>setFrom(e.target.value)}/></Field>
        <Field><FieldLabel htmlFor="an-to">To</FieldLabel><Input id="an-to" type="date" value={to} onChange={e=>setTo(e.target.value)}/></Field>
        <Field><FieldLabel htmlFor="an-version">Content version</FieldLabel><NativeSelect id="an-version" className="w-full" value={version} onChange={e=>setVersion(e.target.value)}><NativeSelectOption value="">All versions</NativeSelectOption>{versions.data?.map(v=><NativeSelectOption key={v.id} value={v.id}>#{v.versionNo} · {v.label}{v.isLive?' (live)':''}</NativeSelectOption>)}</NativeSelect></Field>
        <Field><FieldLabel htmlFor="an-map">Map</FieldLabel><NativeSelect id="an-map" className="w-full" value={map} onChange={e=>setMap(e.target.value)}><NativeSelectOption value="">All maps</NativeSelectOption>{Object.entries(mapNames).map(([code, name]) => <NativeSelectOption key={code} value={code}>{name} ({code})</NativeSelectOption>)}</NativeSelect></Field>
        </div>
        <details className="border-t pt-3">
          <summary className="cursor-pointer text-sm font-medium">Solver filters</summary>
          <div className="mt-3 grid gap-3 sm:grid-cols-2">
        <Field><FieldLabel htmlFor="an-family">Solver family</FieldLabel><NativeSelect id="an-family" className="w-full" value={family} onChange={e=>setFamily(e.target.value)}><NativeSelectOption value="">All families</NativeSelectOption>{enums.data?.solverFamilies.map(v=><NativeSelectOption key={v} value={v}>{familyNames[v] ?? v}</NativeSelectOption>)}</NativeSelect></Field>
        <Field><FieldLabel htmlFor="an-solver">Solver configuration</FieldLabel><NativeSelect id="an-solver" className="w-full" value={solver} onChange={e=>setSolver(e.target.value)}><NativeSelectOption value="">All configurations</NativeSelectOption>{solvers.data?.map(s=><NativeSelectOption value={s.id} key={s.id}>{s.name}</NativeSelectOption>)}</NativeSelect></Field>
          </div>
        </details>
        {canExport&&<ExportCsv query={query} validDates={validDates}/>}
      </section>
      {tab==='comparison'&&<Field className="max-w-xs"><FieldLabel htmlFor="an-group">Group by</FieldLabel><NativeSelect id="an-group" className="w-full" value={group} onChange={e=>setGroup(e.target.value)}><NativeSelectOption value="configuration">Configuration</NativeSelectOption><NativeSelectOption value="family">Family</NativeSelectOption></NativeSelect></Field>}
      {tab==='heatmap'?<div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_22rem]">
        <Panel title="Difficulty heatmap" description="Where events happen on the map. Stronger cells contain more events.">
          <div className="px-6 pb-6">
            {!validDates?<Alert variant="destructive"><AlertDescription>Choose a valid date range of at most 366 days.</AlertDescription></Alert>
            :cellError?<Alert variant="destructive"><AlertDescription>{cellError}</AlertDescription></Alert>
            :needsInput?<Empty title="Choose a map to view its heatmap" />
            :analytics.error?<Alert variant="destructive"><AlertDescription className="flex items-center justify-between gap-4">{errorMessage(analytics.error)}<Button variant="outline" size="sm" onClick={()=>void analytics.refetch()}>Retry</Button></AlertDescription></Alert>
            :!data?.heatmap?<div className="flex items-center justify-center gap-2 p-10 text-sm text-muted-foreground" role="status"><Spinner/>Loading analytics…</div>
            :<div className={cn('transition-opacity',analytics.isPlaceholderData&&'opacity-60')} aria-busy={analytics.isFetching}><HeatmapMap data={data.heatmap}/></div>}
          </div>
        </Panel>
        <aside className="grid gap-4" aria-label="Heatmap options and details">
          <section className="grid gap-4 rounded-xl border bg-card p-4">
            <Field><FieldLabel htmlFor="an-event">Event type</FieldLabel><NativeSelect id="an-event" className="w-full" value={event} onChange={e=>setEvent(e.target.value)}><NativeSelectOption value="player_death">Player death</NativeSelectOption><NativeSelectOption value="player_spotted">Player spotted</NativeSelectOption></NativeSelect></Field>
            <div className="sv-form"><NumericControl label="Cell size" value={cell} min={1} max={50} step={1} sliderMin={1} sliderMax={50} unit="m" onChange={v=>setCell(v!)} onError={setCellError}/></div>
          </section>
          {validDates&&!cellError&&!needsInput&&data?.heatmap&&<HeatmapDetails data={data.heatmap}/>}
        </aside>
      </div>
      :!validDates?<Alert variant="destructive"><AlertDescription>Choose a valid date range of at most 366 days.</AlertDescription></Alert>
      :analytics.error?<Alert variant="destructive"><AlertDescription className="flex items-center justify-between gap-4">{errorMessage(analytics.error)}<Button variant="outline" size="sm" onClick={()=>void analytics.refetch()}>Retry</Button></AlertDescription></Alert>
      :!data?<div className="flex items-center justify-center gap-2 p-10 text-sm text-muted-foreground" role="status"><Spinner/>Loading analytics…</div>
      :<div className={cn('sv-page transition-opacity',analytics.isPlaceholderData&&'opacity-60')} aria-busy={analytics.isFetching}>
        {data.gameplay&&<GameplayPanels data={data.gameplay} map={map.trim()}/>}
        {data.comparison&&<>
          <ComparisonPanel rows={data.comparison} />
          <details className="rounded-xl border bg-card px-5 py-4" onToggle={event => setShowScalability(event.currentTarget.open)}>
            <summary className="cursor-pointer text-sm font-semibold">Solver latency by problem size</summary>
            <p className="py-3 text-sm text-muted-foreground">Replan latency by agent count and graph size, using the same filters.</p>
            {scalability.isFetching && <p role="status" className="text-sm">Loading scalability metrics…</p>}
            {scalability.error && <Alert variant="destructive"><AlertDescription>{errorMessage(scalability.error)} <Button variant="outline" size="sm" onClick={() => void scalability.refetch()}>Retry</Button></AlertDescription></Alert>}
            {scalability.data && <>
              <SolverLatencyScatter rows={scalability.data} />
              {!!scalability.data.length && <details className="border-t pt-3 text-sm">
                <summary className="cursor-pointer font-medium">Latency and sample sizes</summary>
                <ScalabilityTable rows={scalability.data} />
              </details>}
            </>}
          </details>
        </>}
      </div>}
    </>}
  </div>;
}
