import { axiosClient } from '../../services/api/axiosClient';
import { csvFileName, type ExportDataset } from './analyticsPresentation';
import type { AnalyticsContentVersionDto, FunnelDto, WeaponUsageDto, PlaystyleDto, HeatmapDto, AiComparisonRowDto, ScalabilityRowDto, SolverConfigurationDto, CreateSolverConfigurationRequest, UpdateSolverConfigurationRequest } from '../../services/api/contracts';
export interface AnalyticsFilters { source:'human'|'replay';from:string;to:string;contentVersionId?:string;mapCode?:string;solverConfigurationId?:string;family?:string }
export const analyticsApi={
  // Lay cac version cho bo loc telemetry.
  contentVersions:async(signal?:AbortSignal)=>(await axiosClient.get<AnalyticsContentVersionDto[]>('/analytics/content-versions',{signal})).data,
  // Tai funnel, vu khi va loi choi cung luc.
  gameplay:async(q:AnalyticsFilters,signal?:AbortSignal)=>{const [funnel,weapons,playstyle]=await Promise.all([
    axiosClient.get<FunnelDto>('/analytics/funnel',{params:q,signal}),
    axiosClient.get<WeaponUsageDto>('/analytics/weapons',{params:q,signal}),
    axiosClient.get<PlaystyleDto>('/analytics/playstyle',{params:q,signal}),
  ]);return {funnel:funnel.data,weapons:weapons.data,playstyle:playstyle.data};},
  // Gui bo loc va kich thuoc o heatmap.
  heatmap:async(q:AnalyticsFilters,cellSize:number,eventTypes:string[],signal?:AbortSignal)=>(await axiosClient.get<HeatmapDto>('/analytics/heatmap',{params:{...q,cellSize,eventTypes},paramsSerializer:{indexes:null},signal})).data,
  // Tai so sanh solver theo cach gom nhom.
  comparison:async(q:AnalyticsFilters,groupBy:string,signal?:AbortSignal)=>(await axiosClient.get<AiComparisonRowDto[]>('/analytics/ai/comparison',{params:{...q,groupBy},signal})).data,
  // Tai do tre theo kich thuoc bai toan.
  scalability:async(q:AnalyticsFilters,signal?:AbortSignal)=>(await axiosClient.get<ScalabilityRowDto[]>('/analytics/ai/scalability',{params:q,signal})).data,
  // Tai file CSV theo bo loc hien tai (Admin, Analyst).
  exportCsv:async(dataset:ExportDataset,q:AnalyticsFilters)=>{
    try{const response=await axiosClient.get<Blob>('/analytics/export/'+dataset,{params:q,responseType:'blob',timeout:120000});
      return {blob:response.data,fileName:csvFileName(response.headers['content-disposition'] as string|undefined,`${dataset}-${q.source}.csv`)};}
    catch(error){
      // A blob response hides the API's problem JSON from errorMessage: read it back
      const response=(error as {response?:{data?:unknown}}).response,data=response?.data;
      if(response&&data instanceof Blob){try{response.data=JSON.parse(await data.text());}catch{/* not JSON */}}
      throw error;
    }},
  // Lay danh sach cau hinh solver.
  solvers:async(signal?:AbortSignal)=>(await axiosClient.get<SolverConfigurationDto[]>('/solver-configurations',{signal})).data,
  // Lay chi tiet mot cau hinh solver.
  solver:async(id:string)=>(await axiosClient.get<SolverConfigurationDto>('/solver-configurations/'+id)).data,
  // Gui yeu cau tao cau hinh solver.
  create:async(data:CreateSolverConfigurationRequest)=>(await axiosClient.post<SolverConfigurationDto>('/solver-configurations',data)).data,
  // Gui yeu cau cap nhat cau hinh solver.
  update:async(id:string,data:UpdateSolverConfigurationRequest)=>(await axiosClient.put<SolverConfigurationDto>('/solver-configurations/'+id,data)).data,
  // Sao chep cau hinh solver hien tai.
  clone:async(id:string,code:string,name:string)=>(await axiosClient.post<SolverConfigurationDto>('/solver-configurations/'+id+'/clone',{code,name})).data,
  // Doi trang thai hoat dong cua solver.
  active:async(id:string,isActive:boolean)=>(await axiosClient.patch<SolverConfigurationDto>('/solver-configurations/'+id+'/active',{isActive})).data,
  // Gui yeu cau xoa cau hinh solver.
  remove:async(id:string)=>{await axiosClient.delete('/solver-configurations/'+id);},
};
