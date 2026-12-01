import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { RadarClientes } from '../pages/RadarClientes';
import api from '../services/api';

vi.mock('../services/api', () => ({
  default: {
    get: vi.fn(),
    post: vi.fn(),
    patch: vi.fn(),
    delete: vi.fn(),
  },
}));

vi.mock('../components/Layout', () => ({
  Layout: ({ children }: { children: React.ReactNode }) => <div data-testid="layout-mock">{children}</div>,
}));

describe('RadarClientes - Triagem e Filtro por Tags de Categoria', () => {
  const leadsTriagemMock = [
    {
      id: 1,
      nome: 'Açougue Boi Nobre',
      telefone: '(16) 99111-1111',
      endereco: 'Rua A, 100',
      cidade: 'Franca',
      estado: 'SP',
      categoria: 'Açougue',
      status: 'Novo',
      dataCaptura: '2026-11-10T10:00:00Z',
    },
    {
      id: 2,
      nome: 'Casa de Carnes Premium',
      telefone: '(16) 99222-2222',
      endereco: 'Rua B, 200',
      cidade: 'Franca',
      estado: 'SP',
      categoria: 'Casa de Carnes',
      status: 'Contatado',
      dataCaptura: '2026-11-10T11:00:00Z',
    },
    {
      id: 3,
      nome: 'Açougue da Esquina',
      telefone: '(16) 99333-3333',
      endereco: 'Rua C, 300',
      cidade: 'Franca',
      estado: 'SP',
      categoria: 'Açougue',
      status: 'Contatado',
      dataCaptura: '2026-11-10T12:00:00Z',
    },
  ];

  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.setItem('@Autonomax:selectedNegocioId', '1');
    vi.mocked(api.get).mockResolvedValue({ data: leadsTriagemMock });
  });

  it('deve validar formulário preenchido apenas com espaços ao clicar em Escanear', async () => {
    const user = userEvent.setup();
    render(
      <MemoryRouter>
        <RadarClientes />
      </MemoryRouter>
    );

    await waitFor(() => {
      expect(api.get).toHaveBeenCalledWith('/Prospeccao/triagem/1');
    });

    const inputs = screen.getAllByRole('textbox');
    await user.type(inputs[0], '   ');
    await user.type(inputs[1], '   ');
    await user.click(screen.getByRole('button', { name: /Escanear$/i }));

    expect(await screen.findByText(/Preencha a cidade e o segmento para realizar a busca/i)).toBeInTheDocument();
  });

  it('deve filtrar leads na aba Triagem usando tags de categoria combinadas com status e busca textual', async () => {
    const user = userEvent.setup();
    render(
      <MemoryRouter>
        <RadarClientes />
      </MemoryRouter>
    );

    await waitFor(() => {
      expect(api.get).toHaveBeenCalledWith('/Prospeccao/triagem/1');
    });

    await user.click(screen.getByRole('button', { name: /Leads em Triagem/i }));

    // Todos os 3 leads devem aparecer inicialmente
    expect(await screen.findByText('Açougue Boi Nobre')).toBeInTheDocument();
    expect(screen.getByText('Casa de Carnes Premium')).toBeInTheDocument();
    expect(screen.getByText('Açougue da Esquina')).toBeInTheDocument();

    // Clica na tag da barra de categorias "Casa de Carnes" (com contagem 1)
    await user.click(screen.getByRole('button', { name: /Casa de Carnes\s*1/i }));

    expect(screen.getByText('Casa de Carnes Premium')).toBeInTheDocument();
    expect(screen.queryByText('Açougue Boi Nobre')).not.toBeInTheDocument();
    expect(screen.queryByText('Açougue da Esquina')).not.toBeInTheDocument();

    // Seleciona tag "Açougue" (com contagem 2)
    await user.click(screen.getByRole('button', { name: /Açougue\s*2/i }));
    expect(screen.getByText('Açougue Boi Nobre')).toBeInTheDocument();
    expect(screen.getByText('Açougue da Esquina')).toBeInTheDocument();
    expect(screen.queryByText('Casa de Carnes Premium')).not.toBeInTheDocument();

    // Combina com filtro de status "Contatados" -> deve sobrar apenas "Açougue da Esquina"
    await user.click(screen.getByRole('button', { name: /^Contatados$/i }));
    expect(screen.getByText('Açougue da Esquina')).toBeInTheDocument();
    expect(screen.queryByText('Açougue Boi Nobre')).not.toBeInTheDocument();

    // Volta para "Todas" e "Todos" e usa busca por texto
    await user.click(screen.getByRole('button', { name: /Todas\s*3/i }));
    await user.click(screen.getByRole('button', { name: /^Todos$/i }));
    await user.type(screen.getByPlaceholderText(/Filtrar por nome ou telefone/i), '99111');

    expect(screen.getByText('Açougue Boi Nobre')).toBeInTheDocument();
    expect(screen.queryByText('Casa de Carnes Premium')).not.toBeInTheDocument();
  });
});
