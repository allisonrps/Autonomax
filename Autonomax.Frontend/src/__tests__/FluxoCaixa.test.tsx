import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { FluxoCaixa } from '../pages/FluxoCaixa';
import api from '../services/api';

vi.mock('../services/api', () => ({
  default: {
    get: vi.fn(),
    put: vi.fn(),
    delete: vi.fn(),
  },
}));

vi.mock('../components/Layout', () => ({
  Layout: ({ children }: { children: React.ReactNode }) => <div data-testid="layout-mock">{children}</div>,
}));

describe('FluxoCaixa - KPIs Mensais, Média Diária e Filtros', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.setItem('@Autonomax:selectedNegocioId', '1');
  });

  it('deve exibir Média Diária com exatamente 2 casas decimais e calcular KPIs corretamente', async () => {
    const user = userEvent.setup();

    // Novembro/2026 tem 30 dias -> Entradas totais = 1000 + 300 = 1300 -> 1300 / 30 = 43,333333... => deve exibir R$ 43,33
    vi.mocked(api.get).mockResolvedValueOnce({
      data: [
        {
          id: 1,
          descricao: '10x Cartaz G',
          valor: 1000,
          desconto: 50,
          tipo: 'Entrada',
          status: 'Pago',
          metodoPagamento: 'Pix',
          data: '2026-11-10T10:00:00',
          itens: [{ nome: 'Cartaz G', quantidade: 10 }],
        },
        {
          id: 2,
          descricao: 'Compra Tinta',
          valor: 250,
          desconto: 0,
          tipo: 'Saida',
          status: 'Pago',
          metodoPagamento: 'Pix',
          data: '2026-11-12T14:00:00',
          itens: [{ nome: 'Compra Tinta', quantidade: 1 }],
        },
        {
          id: 3,
          descricao: 'Pedido Pendente',
          valor: 300,
          desconto: 0,
          tipo: 'Entrada',
          status: 'Pendente',
          metodoPagamento: 'Pix',
          data: '2026-11-15T09:00:00',
          itens: [{ nome: 'Pedido Pendente', quantidade: 1 }],
        },
      ],
    });

    render(
      <MemoryRouter initialEntries={['/fluxo-caixa/11/2026']}>
        <Routes>
          <Route path="/fluxo-caixa/:mes/:ano" element={<FluxoCaixa />} />
        </Routes>
      </MemoryRouter>
    );

    await waitFor(() => {
      expect(api.get).toHaveBeenCalledWith('/Transacoes/por-periodo/1?mes=11&ano=2026');
    });

    // Abre o Painel de Saldos
    await user.click(screen.getByRole('button', { name: /Painel de Saldos/i }));

    // Valida Média Diária: 1300 / 30 = 43,33 (exatamente 2 decimais)
    const mediaDiariaEl = screen.getByTitle(/Média Diária:/i);
    expect(mediaDiariaEl).toHaveTextContent('R$ 43,33');
    expect(mediaDiariaEl.textContent).not.toMatch(/43,333/);

    // Valida Receitas (1000 + 300 = 1300), Despesas (250), Descontos (50), A Receber (300), Caixa Líquido (1050)
    expect(screen.getByTitle(/Receitas:/i)).toHaveTextContent('R$ 1.300,00');
    expect(screen.getByTitle(/Despesas:/i)).toHaveTextContent('R$ 250,00');
    expect(screen.getByTitle(/Descontos:/i)).toHaveTextContent('R$ 50,00');
    expect(screen.getByTitle(/A Receber:/i)).toHaveTextContent('R$ 300,00');
    expect(screen.getByTitle(/Caixa Líquido:/i)).toHaveTextContent('R$ 1.050,00');
  });

  it('deve filtrar lançamentos por Receitas, Despesas e Pendentes', async () => {
    const user = userEvent.setup();

    vi.mocked(api.get).mockResolvedValueOnce({
      data: [
        {
          id: 10,
          descricao: '2x Cartaz Premium',
          valor: 400,
          tipo: 'Entrada',
          status: 'Pago',
          metodoPagamento: 'Pix',
          data: '2026-11-05T11:00:00',
          cliente: { id: 1, nome: 'Açougue Central' },
          itens: [{ nome: 'Cartaz Premium', quantidade: 2 }],
        },
        {
          id: 11,
          descricao: 'Aluguel Loja',
          valor: 900,
          tipo: 'Saida',
          status: 'Pago',
          metodoPagamento: 'Pix',
          data: '2026-11-06T12:00:00',
          fornecedor: { id: 2, nome: 'Imobiliária Franca' },
          itens: [{ nome: 'Aluguel Loja', quantidade: 1 }],
        },
        {
          id: 12,
          descricao: '1x Banner Lona',
          valor: 150,
          tipo: 'Entrada',
          status: 'Pendente',
          metodoPagamento: 'Pix',
          data: '2026-11-07T15:00:00',
          cliente: { id: 3, nome: 'Mercado Novo' },
          itens: [{ nome: 'Banner Lona', quantidade: 1 }],
        },
      ],
    });

    render(
      <MemoryRouter initialEntries={['/fluxo-caixa/11/2026']}>
        <Routes>
          <Route path="/fluxo-caixa/:mes/:ano" element={<FluxoCaixa />} />
        </Routes>
      </MemoryRouter>
    );

    expect(await screen.findByText(/2x Cartaz Premium/i)).toBeInTheDocument();
    expect(screen.getByText(/1x Aluguel Loja/i)).toBeInTheDocument();

    // Filtra apenas Despesas
    await user.click(screen.getByTitle('Despesas'));
    expect(screen.getByText(/1x Aluguel Loja/i)).toBeInTheDocument();
    expect(screen.queryByText(/2x Cartaz Premium/i)).not.toBeInTheDocument();

    // Filtra apenas Pendentes
    await user.click(screen.getByTitle('Pendentes'));
    expect(screen.getByText(/1x Banner Lona/i)).toBeInTheDocument();
    expect(screen.queryByText(/1x Aluguel Loja/i)).not.toBeInTheDocument();

    // Filtra apenas Receitas
    await user.click(screen.getByTitle('Receitas'));
    expect(screen.getByText(/2x Cartaz Premium/i)).toBeInTheDocument();
    expect(screen.getByText(/1x Banner Lona/i)).toBeInTheDocument();
    expect(screen.queryByText(/1x Aluguel Loja/i)).not.toBeInTheDocument();
  });
});
