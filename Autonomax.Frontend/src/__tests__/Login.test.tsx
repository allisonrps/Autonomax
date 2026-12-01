import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Login } from '../pages/Login';
import api from '../services/api';

vi.mock('../services/api', () => ({
  default: {
    post: vi.fn(),
  },
}));

describe('Login - Fluxos de Autenticação', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    Object.defineProperty(window, 'location', {
      configurable: true,
      value: { href: '' },
    });
  });

  it('deve autenticar usuário, salvar token/perfil no localStorage e redirecionar para /perfil', async () => {
    const user = userEvent.setup();
    vi.mocked(api.post).mockResolvedValueOnce({
      data: {
        token: 'jwt-12345',
        usuario: { id: 1, nome: 'Allison', email: 'allison@teste.com' },
      },
    });

    render(<Login />);

    await user.type(screen.getByPlaceholderText('seu@email.com'), 'allison@teste.com');
    await user.type(screen.getByPlaceholderText('••••••••'), 'Senha@123');
    await user.click(screen.getByRole('button', { name: /Entrar no Sistema/i }));

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/Auth/login', {
        email: 'allison@teste.com',
        senha: 'Senha@123',
      });
      expect(localStorage.getItem('@Autonomax:token')).toBe('jwt-12345');
      expect(localStorage.getItem('@Autonomax:user')).toContain('allison@teste.com');
      expect(window.location.href).toBe('/perfil');
    });
  });

  it('deve exibir mensagem de erro quando as credenciais forem rejeitadas', async () => {
    const user = userEvent.setup();
    vi.mocked(api.post).mockRejectedValueOnce({
      response: { data: { message: 'E-mail ou senha incorretos.' } },
    });

    render(<Login />);

    await user.type(screen.getByPlaceholderText('seu@email.com'), 'errado@teste.com');
    await user.type(screen.getByPlaceholderText('••••••••'), 'senha-errada');
    await user.click(screen.getByRole('button', { name: /Entrar no Sistema/i }));

    expect(await screen.findByText('E-mail ou senha incorretos.')).toBeInTheDocument();
    expect(localStorage.getItem('@Autonomax:token')).toBeNull();
  });
});
