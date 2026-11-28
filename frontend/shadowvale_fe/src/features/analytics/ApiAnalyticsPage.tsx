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
import { ComparisonPanel, GameplayPanels, MetricTiles, MetricsTable, ScalabilityTable } from './AnalyticsDashboardPanels';
import { familyNames, mapNames, num } from './analyticsPresentation';
import { SolverLatencyScatter } from './TelemetryCharts';
import { mapImage } from './mapImages';
type Gameplay=Awaited<ReturnType<typeof analyticsApi.gameplay>>;
type Data={gameplay?:Gameplay;heatmap?:HeatmapDto;comparison?:AiComparisonRowDto[]};
function Heatmap({data}:{data:HeatmapDto}){
  const map=data.map,nodes=map?.nodes.map(n=>({x:Number(n.x),z:Number(n.z),cover:n.cover,escape:n.escape}))??[];
  if(!data.cells.length&&!nodes.length)return <Empty title="No spatial events"/>;
  const size=Number(data.cellSize),cells=data.cells.map(c=>({x:Number(c.x),y:Number(c.y),count:Number(c.count)}));
  // The map's picture and nav graph (world X/Z, same axes as the cells) set the frame so cells sit on the map
  const image=mapImage(data.mapCode);
  const xs=[...cells.flatMap(c=>[c.x,c.x+size]),...nodes.map(n=>n.x)],zs=[...cells.flatMap(c=>[c.y,c.y+size]),...nodes.map(n=>n.z)];
  const pad=image?0:size;
  const minX=Math.min(...xs,...(image?[image.minX]:[]))-pad,maxX=Math.max(...xs,...(image?[image.maxX]:[]))+pad;
  const minZ=Math.min(...zs,...(image?[image.minZ]:[]))-pad,maxZ=Math.max(...zs,...(image?[image.maxZ]:[]))+pad;
  const width=Math.max(size,maxX-minX),height=Math.max(size,maxZ-minZ);
  const dot=Math.max(width,height)/320,max=Math.max(1,...cells.map(c=>c.count));
  const edges=map?.edges.map(e=>[Number(e[0]),Number(e[1])]).filter(([a,b])=>nodes[a]&&nodes[b])??[];
  // On the picture the graph is drawn in white so it stays readable over grass, water and roofs
  const line=image?'#fff':'var(--muted-foreground)';
  // Sequential: one hue, opacity grows with the event count.
  const hotspots = [...cells].sort((a, b) => b.count - a.count).slice(0, 10);
  return <div className="grid gap-3 px-6 pb-6">
    <svg role="img" aria-label={"Difficulty heatmap for "+data.mapCode} viewBox={`${minX} ${-minZ-height} ${width} ${height}`} className="h-120 w-full rounded-lg bg-muted">
      {image&&<image href={image.url} x={image.minX} y={-image.maxZ} width={image.maxX-image.minX} height={image.maxZ-image.minZ} preserveAspectRatio="none"/>}
      {edges.length>0&&<path d={edges.map(([a,b])=>`M${nodes[a].x} ${-nodes[a].z}L${nodes[b].x} ${-nodes[b].z}`).join('')} fill="none" stroke={line} strokeOpacity={image?0.12:0.3} strokeWidth={1} vectorEffect="non-scaling-stroke"/>}
      {nodes.filter(n=>n.cover).map((n,i)=><circle key={'c'+i} cx={n.x} cy={-n.z} r={dot} fill={line} fillOpacity={image?0.7:0.55}/>)}
      {cells.map(c => <rect key={c.x+':'+c.y} x={c.x} y={-c.y-size} width={size} height={size} fill="var(--chart-3)" fillOpacity={0.35+0.6*c.count/max} stroke="#fff" strokeOpacity={0.6} strokeWidth={0.5} vectorEffect="non-scaling-stroke"><title>X {c.x}, Z {c.y}: {c.count} events</title></rect>)}
      {nodes.filter(n=>n.escape).map((n,i)=><circle key={'e'+i} cx={n.x} cy={-n.z} r={dot*2.2} fill="none" stroke={image?'#fff':'var(--foreground)'} strokeWidth={1.5} vectorEffect="non-scaling-stroke"><title>Exit · X {num(n.x)}, Z {num(n.z)}</title></circle>)}
    </svg>
    <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-xs text-muted-foreground">
      <span className="flex items-center gap-2">Fewer<span className="h-2 w-24 rounded-sm bg-linear-to-r from-chart-3/35 to-chart-3/95"/>{max} events per cell</span>
      {nodes.length>0&&<>
        <span className="flex items-center gap-1.5"><span className="h-px w-4 bg-muted-foreground/60"/>Walkable path</span>
        <span className="flex items-center gap-1.5"><span className="size-1.5 rounded-full bg-muted-foreground"/>Cover</span>
        <span className="flex items-center gap-1.5"><span className="size-2.5 rounded-full border-[1.5px] border-foreground"/>Exit</span>
      </>}
      <span>X increases right · Z increases up · {size} m cells</span>
    </div>
    {!nodes.length&&<p className="text-xs text-muted-foreground">The published content has no navigation graph for this map, so cells are shown without the map.</p>}
    {!cells.length?<p className="text-sm text-muted-foreground">No events of this type in the selected range.</p>
    :<details className="rounded-lg border px-4 py-3 text-sm"><summary className="cursor-pointer font-medium">Highest event counts</summary>
      <MetricsTable headers={['World X', 'World Z', 'Events']} rows={hotspots.map(cell => [num(cell.x), num(cell.y), num(cell.count)])}/>
    </details>}
  </div>;
}
// The date inputs are local days; toISOString() would give the UTC day, a day behind before 07:00 in Vietnam
const localDay=(d:Date)=>`${d.getFullYear()}-${String(d.getMonth()+1).padStart(2,'0')}-${String(d.getDate()).padStart(2,'0')}`;
const tabs=[['gameplay','Gameplay'],['heatmap','Difficulty heatmap'],['comparison','AI comparison'],['solvers','Solver configurations']] as const;
type Tab=typeof tabs[number][0];
export function ApiAnalyticsPage(){
  const [tab,setTab]=useState<Tab>('gameplay'),[from,setFrom]=useState(()=>localDay(new Date(Date.now()-7*86400000))),[to,setTo]=useState(()=>localDay(new Date())),[source,setSource]=useState<'human'|'replay'>('human');
  const [version,setVersion]=useState(''),[map,setMap]=useState(''),[family,setFamily]=useState(''),[solver,setSolver]=useState(''),[group,setGroup]=useState('family');
  const [cell,setCell]=useState(5),[cellError,setCellError]=useState(''),[event,setEvent]=useState('player_death');
  const enums=useQuery({queryKey:['enums'],queryFn:contentApi.enums,staleTime:Infinity});
  // Published versions only: telemetry can only come from a version the game downloaded. Same list for every role.
  const versions=useQuery({queryKey:['analytics-content-versions'],queryFn:({signal})=>analyticsApi.contentVersions(signal)});
  const solvers=useQuery({queryKey:['solver-configurations'],queryFn:({signal})=>analyticsApi.solvers(signal)});
  const start=new Date(from+'T00:00:00'),end=new Date(to+'T23:59:59.999');
  const validDates=Number.isFinite(start.getTime())&&Number.isFinite(end.getTime())&&end>=start&&(end.getTime()-start.getTime())<=366*86400000;
  const query:AnalyticsFilters={source,from:validDates?start.toISOString():'',to:validDates?end.toISOString():'',...(version?{contentVersionId:version}:{}),...(map.trim()?{mapCode:map.trim()}:{}),...(family?{family}:{}),...(solver?{solverConfigurationId:solver}:{})};
  const needsInput=tab==='heatmap'&&!map.trim();
  const extra=tab==='heatmap'?{cell,event}:tab==='comparison'?{group}:{};
  const analytics=useQuery({
    queryKey:['analytics',tab,query,extra],
    enabled:tab!=='solvers'&&validDates&&!needsInput&&!(tab==='heatmap'&&cellError),
    queryFn:async({signal}):Promise<Data>=>{
      if(tab==='gameplay')return {gameplay:await analyticsApi.gameplay(query,signal)};
      if(tab==='heatmap')return {heatmap:await analyticsApi.heatmap(query,cell,[event],signal)};
      return {comparison:await analyticsApi.comparison(query,group,signal)};
    },
    // A filter change keeps the same tab's numbers on screen (dimmed) until the new slice arrives.
    placeholderData:(previous,previousQuery)=>previousQuery?.queryKey[1]===tab?previous:undefined,
  });
  const [showScalability, setShowScalability] = useState(false);
  const scalability = useQuery({
    queryKey: ['analytics', 'scalability', query],
    enabled: tab === 'comparison' && validDates && showScalability,
    queryFn: ({ signal }) => analyticsApi.scalability(query, signal),
  });
  const data=analytics.data;
  return <div className="sv-page"><PageHeading title="Telemetry analytics" description="Gameplay progression, difficulty and enemy AI performance." action={<Button variant="outline" disabled={analytics.isFetching || versions.isFetching} onClick={() => { void versions.refetch(); void solvers.refetch(); if (tab !== 'solvers' && validDates && !needsInput && !(tab === 'heatmap' && cellError)) void analytics.refetch(); }}>Refresh</Button>} />
    <Tabs value={tab} onValueChange={value=>setTab(value as Tab)} className="overflow-x-auto">
      <TabsList variant="line" aria-label="Analytics views">{tabs.map(([id,label])=><TabsTrigger key={id} value={id} className="flex-none">{label}</TabsTrigger>)}</TabsList>
    </Tabs>
    {tab==='solvers'?<SolverConfigurations enums={enums.data}/>:<>
      <section className="grid gap-4 rounded-xl border bg-card p-4" aria-label="Analytics filters">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="flex items-center gap-2 text-sm font-semibold"><Icon name="list_alt" /> Filters</h2>
          <span role="status" className="text-xs text-muted-foreground">{analytics.isFetching ? 'Updating analytics…' : analytics.dataUpdatedAt ? 'Updated ' + new Date(analytics.dataUpdatedAt).toLocaleString() : ''}</span>
        </div>
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-5">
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
      </section>
      {tab==='heatmap'&&<div className="grid items-start gap-4 sm:grid-cols-2 lg:max-w-3xl"><Field><FieldLabel htmlFor="an-event">Event type</FieldLabel><NativeSelect id="an-event" className="w-full" value={event} onChange={e=>setEvent(e.target.value)}><NativeSelectOption value="player_death">Player death</NativeSelectOption><NativeSelectOption value="player_spotted">Player spotted</NativeSelectOption></NativeSelect></Field><div className="sv-form"><NumericControl label="Cell size" value={cell} min={1} max={50} step={1} sliderMin={1} sliderMax={50} unit="m" onChange={v=>setCell(v!)} onError={setCellError}/></div></div>}
      {tab==='comparison'&&<Field className="max-w-xs"><FieldLabel htmlFor="an-group">Group by</FieldLabel><NativeSelect id="an-group" className="w-full" value={group} onChange={e=>setGroup(e.target.value)}><NativeSelectOption value="configuration">Configuration</NativeSelectOption><NativeSelectOption value="family">Family</NativeSelectOption></NativeSelect></Field>}
      {!validDates?<Alert variant="destructive"><AlertDescription>Choose a valid date range of at most 366 days.</AlertDescription></Alert>
      :cellError&&tab==='heatmap'?<Alert variant="destructive"><AlertDescription>{cellError}</AlertDescription></Alert>
      :needsInput?<Empty title="Choose a map to view its heatmap" />
      :analytics.error?<Alert variant="destructive"><AlertDescription className="flex items-center justify-between gap-4">{errorMessage(analytics.error)}<Button variant="outline" size="sm" onClick={()=>void analytics.refetch()}>Retry</Button></AlertDescription></Alert>
      :!data?<div className="flex items-center justify-center gap-2 p-10 text-sm text-muted-foreground" role="status"><Spinner/>Loading analytics…</div>
      :<div className={cn('sv-page transition-opacity',analytics.isPlaceholderData&&'opacity-60')} aria-busy={analytics.isFetching}>
        {data.gameplay&&<GameplayPanels data={data.gameplay} map={map.trim()}/>}
        {data.heatmap&&<>
          <MetricTiles items={[
            { label: 'Map', value: mapNames[data.heatmap.mapCode] ?? data.heatmap.mapCode, note: data.heatmap.mapCode },
            { label: 'Events', value: num(data.heatmap.cells.reduce((sum, cell) => sum + Number(cell.count), 0)), note: data.heatmap.eventTypes.includes('player_death') ? 'Player deaths' : 'Player spotted events' },
            { label: 'Active cells', value: num(data.heatmap.cells.length), note: data.heatmap.cellSize + ' m grid' },
          ]} />
          <Panel title="Difficulty heatmap" description="Where events happen on the map. Stronger cells contain more events."><Heatmap data={data.heatmap}/></Panel>
        </>}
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
