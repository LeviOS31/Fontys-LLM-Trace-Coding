import { ArcElement, Chart as ChartJS, Legend, Tooltip, type Plugin } from 'chart.js';
import { Doughnut } from 'react-chartjs-2';

ChartJS.register(ArcElement, Tooltip, Legend);

const CHART_COLORS = [
  '#30a46c', '#0090ff', '#6e56cf', '#f76b15',
  '#12a594', '#e5484d', '#00a2c7', '#8b8d98',
];

const percentLabels: Plugin<'doughnut'> = {
  id: 'percentLabels',
  afterDatasetsDraw(chart) {
    const { ctx } = chart;
    const values = chart.data.datasets[0].data as number[];
    const total = values.reduce((sum, v) => sum + v, 0);
    if (total === 0) return;

    ctx.save();
    ctx.fillStyle = '#fff';
    ctx.font = '600 14px sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    chart.getDatasetMeta(0).data.forEach((arc, i) => {
      const pct = Math.round((values[i] / total) * 100);
      if (pct < 4) return;
      const { x, y } = arc.tooltipPosition(false);
      if (x === null || y === null) return;
      ctx.fillText(`${pct}%`, x, y);
    });
    ctx.restore();
  },
};

interface AxialCodeSlice {
  readonly label: string;
  readonly openCodeCount: number;
}

interface Props {
  readonly codes: AxialCodeSlice[];
  readonly onSelect: (label: string) => void;
}

export default function AxialCodeDonutChart({ codes, onSelect }: Props) {
  return (
    <div style={{ height: 360 }}>
      <Doughnut
        plugins={[percentLabels]}
        data={{
          labels: codes.map((c) => c.label),
          datasets: [
            {
              data: codes.map((c) => c.openCodeCount),
              backgroundColor: codes.map((_, i) => CHART_COLORS[i % CHART_COLORS.length]),
              borderColor: '#fff',
              borderWidth: 2,
              hoverOffset: 6,
            },
          ],
        }}
        options={{
          maintainAspectRatio: false,
          cutout: '55%',
          plugins: {
            legend: { position: 'right' },
            tooltip: {
              callbacks: {
                label: (ctx) => ` ${ctx.label}: ${ctx.parsed} open codes`,
              },
            },
          },
          onClick: (_event, elements) => {
            if (elements.length > 0) onSelect(codes[elements[0].index].label);
          },
          onHover: (event, elements) => {
            const target = event.native?.target as HTMLElement | undefined;
            if (target) target.style.cursor = elements.length > 0 ? 'pointer' : 'default';
          },
        }}
      />
    </div>
  );
}