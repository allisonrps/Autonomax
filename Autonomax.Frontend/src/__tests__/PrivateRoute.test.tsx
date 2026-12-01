import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { PrivateRoute } from '../components/PrivateRoute';

describe('PrivateRoute - Proteção de Rotas Autenticadas', () => {
  it('deve exibir tela de Sessão Expirada quando não houver token salvo', () => {
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <PrivateRoute>
          <div>Conteúdo Privado Financeiro</div>
        </PrivateRoute>
      </MemoryRouter>
    );

    expect(screen.getByText(/Sessão Expirada/i)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Ir para Login/i })).toHaveAttribute('href', '/login');
    expect(screen.queryByText('Conteúdo Privado Financeiro')).not.toBeInTheDocument();
  });

  it('deve renderizar o conteúdo protegido quando existir token no localStorage', () => {
    localStorage.setItem('@Autonomax:token', 'jwt-token-valido');

    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <PrivateRoute>
          <div>Conteúdo Privado Financeiro</div>
        </PrivateRoute>
      </MemoryRouter>
    );

    expect(screen.getByText('Conteúdo Privado Financeiro')).toBeInTheDocument();
    expect(screen.queryByText(/Sessão Expirada/i)).not.toBeInTheDocument();
  });
});
