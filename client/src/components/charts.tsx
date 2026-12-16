import type { ReactNode } from 'react';
import {
  ResponsiveContainer, BarChart, Bar, XAxis, YAxis, Tooltip, CartesianGrid, Legend, LineChart, Line, PieChart, Pie, Cell, AreaChart, Area, ComposedChart,
} from 'recharts';

export const COLORS = ['#4f46e5', '#10b981', '#f59e0b', '#ef4444', '#06b6d4', '#a855f7', '#f97316', '#64748b', '#ec4899', '#84cc16'];
const axis = { fontSize: 11, fill: '#64748b' };
const grid = <CartesianGrid strokeDasharray="3 3" stroke="#eef2f7" vertical={false} />;
const tip = { contentStyle: { borderRadius: 10, border: '1px solid #e2e8f0', fontSize: 12, boxShadow: '0 8px 24px rgba(15,23,42,.08)' } };

export function ChartBox({ height = 260, children }: { height?: number; children: ReactNode }) {
  return <div style={{ height }} className="w-full"><ResponsiveContainer>{children as any}</ResponsiveContainer></div>;
}

type Series = { key: string; name: string; color?: string; type?: 'bar' | 'line'; stack?: string; yAxisId?: string };
export function Bars({ data, x, series, height, onClick, horizontal, rightAxis, xFormatter }: { data: any[]; x: string; series: Series[]; height?: number; onClick?: (row: any) => void; horizontal?: boolean; rightAxis?: boolean; xFormatter?: (v: any) => string }) {
  return (
    <ChartBox height={height}>
      <ComposedChart data={data} layout={horizontal ? 'vertical' : 'horizontal'} margin={{ top: 8, right: 8, left: horizontal ? 24 : -12, bottom: 0 }}
        onClick={(e: any) => { if (onClick && e?.activePayload?.[0]) onClick(e.activePayload[0].payload); }}>
        {grid}
        {horizontal ? <><XAxis type="number" tick={axis} allowDecimals={false} /><YAxis type="category" dataKey={x} tick={axis} width={110} /></>
          : <><XAxis dataKey={x} tick={axis} tickFormatter={xFormatter} interval="preserveStartEnd" /><YAxis yAxisId="l" tick={axis} allowDecimals={false} />{rightAxis && <YAxis yAxisId="r" orientation="right" tick={axis} unit="%" domain={[0, 100]} />}</>}
        <Tooltip {...tip} cursor={{ fill: '#f1f5f9' }} labelFormatter={xFormatter} />
        <Legend wrapperStyle={{ fontSize: 12 }} iconType="circle" iconSize={8} />
        {series.map((s, i) => s.type === 'line'
          ? <Line key={s.key} yAxisId={horizontal ? undefined : s.yAxisId || 'l'} type="monotone" dataKey={s.key} name={s.name} stroke={s.color || COLORS[i]} strokeWidth={2} dot={{ r: 2 }} />
          : <Bar key={s.key} yAxisId={horizontal ? undefined : s.yAxisId || 'l'} dataKey={s.key} name={s.name} fill={s.color || COLORS[i]} stackId={s.stack} radius={s.stack ? 0 : horizontal ? [0, 4, 4, 0] : [4, 4, 0, 0]} maxBarSize={36} cursor={onClick ? 'pointer' : undefined} />)}
      </ComposedChart>
    </ChartBox>
  );
}

export function Donut({ data, height = 240, onClick }: { data: { name: string; value: number; color?: string }[]; height?: number; onClick?: (row: any) => void }) {
  const total = data.reduce((s, d) => s + d.value, 0);
  return (
    <div className="relative">
      <ChartBox height={height}>
        <PieChart>
          <Pie data={data} dataKey="value" nameKey="name" innerRadius="58%" outerRadius="85%" paddingAngle={2} onClick={(d: any) => onClick?.(d.payload || d)} cursor={onClick ? 'pointer' : undefined}>
            {data.map((d, i) => <Cell key={i} fill={d.color || COLORS[i % COLORS.length]} stroke="#fff" />)}
          </Pie>
          <Tooltip {...tip} />
          <Legend wrapperStyle={{ fontSize: 11 }} iconType="circle" iconSize={8} layout="vertical" align="right" verticalAlign="middle" />
        </PieChart>
      </ChartBox>
      <div className="pointer-events-none absolute left-0 top-0 flex h-full items-center" style={{ width: 'calc(100% - 150px)' }}>
        <div className="w-full text-center"><p className="text-2xl font-semibold text-slate-800">{total}</p><p className="text-[11px] text-slate-400">total</p></div>
      </div>
    </div>
  );
}

export function Trend({ data, x, series, height, xFormatter }: { data: any[]; x: string; series: Series[]; height?: number; xFormatter?: (v: any) => string }) {
  return (
    <ChartBox height={height}>
      <AreaChart data={data} margin={{ top: 8, right: 8, left: -12, bottom: 0 }}>
        <defs>{series.map((s, i) => <linearGradient key={s.key} id={`g-${s.key}`} x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stopColor={s.color || COLORS[i]} stopOpacity={0.25} /><stop offset="100%" stopColor={s.color || COLORS[i]} stopOpacity={0} /></linearGradient>)}</defs>
        {grid}
        <XAxis dataKey={x} tick={axis} tickFormatter={xFormatter} />
        <YAxis tick={axis} allowDecimals={false} />
        <Tooltip {...tip} labelFormatter={xFormatter} />
        <Legend wrapperStyle={{ fontSize: 12 }} iconType="circle" iconSize={8} />
        {series.map((s, i) => <Area key={s.key} type="monotone" dataKey={s.key} name={s.name} stroke={s.color || COLORS[i]} fill={`url(#g-${s.key})`} strokeWidth={2} />)}
      </AreaChart>
    </ChartBox>
  );
}

export function Lines({ data, x, series, height, unit }: { data: any[]; x: string; series: Series[]; height?: number; unit?: string }) {
  return (
    <ChartBox height={height}>
      <LineChart data={data} margin={{ top: 8, right: 8, left: -12, bottom: 0 }}>
        {grid}<XAxis dataKey={x} tick={axis} /><YAxis tick={axis} unit={unit} /><Tooltip {...tip} /><Legend wrapperStyle={{ fontSize: 12 }} iconType="circle" iconSize={8} />
        {series.map((s, i) => <Line key={s.key} type="monotone" dataKey={s.key} name={s.name} stroke={s.color || COLORS[i]} strokeWidth={2} connectNulls />)}
      </LineChart>
    </ChartBox>
  );
}
export { BarChart };
