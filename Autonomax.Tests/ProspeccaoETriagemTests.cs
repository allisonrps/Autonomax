using Autonomax.Backend.Controllers;
using Autonomax.Backend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Autonomax.Backend.Tests;

public class ProspeccaoETriagemTests
{
    [Fact]
    public async Task BuscarLeads_DeveRetornarBadRequestQuandoCidadeOuSegmentoVazios()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new ProspeccaoController(db), usuarioId: 1);

        Assert.IsType<BadRequestObjectResult>(await controller.BuscarLeads("", "Açougue"));
        Assert.IsType<BadRequestObjectResult>(await controller.BuscarLeads("Franca", "   "));
    }

    [Fact]
    public async Task ImportarLote_DeveImportarClientesComTagsLimparTelefoneEIgnorarDuplicatas()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);

        // Cliente já existente na carteira
        db.Clientes.Add(new Cliente
        {
            Nome = "Açougue Boi Gordo",
            Celular = "16991112222",
            NegocioId = 1
        });
        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new ProspeccaoController(db), usuarioId: 1);

        var dto = new ImportarLoteDto
        {
            NegocioId = 1,
            Leads = new List<LeadComercioDto>
            {
                // Duplicado por telefone (mesmo número com máscara diferente)
                new() { Nome = "Outro Nome", Telefone = "(16) 99111-2222", Cidade = "Franca", Categoria = "Açougue" },
                // Duplicado por nome (case-insensitive)
                new() { Nome = "açougue boi gordo", Telefone = "(16) 98888-7777", Cidade = "Franca", Categoria = "Açougue" },
                // Lead novo válido
                new() { Nome = "Casa de Carnes Estrela", Telefone = "(16) 99222-3333", Endereco = "Rua Principal, 100", Cidade = "Franca", Estado = "SP", Categoria = "Casa de Carnes", Origem = "Google Maps" }
            }
        };

        var result = Assert.IsType<OkObjectResult>(await controller.ImportarLote(dto));
        using var doc = TestHelpers.SerializarParaJson(result.Value);

        Assert.Equal(1, doc.RootElement.GetProperty("importados").GetInt32());
        Assert.Equal(2, doc.RootElement.GetProperty("ignoradosExistentes").GetInt32());

        var clienteImportado = await db.Clientes.FirstOrDefaultAsync(c => c.Nome == "Casa de Carnes Estrela");
        Assert.NotNull(clienteImportado);
        Assert.Equal("16992223333", clienteImportado!.Celular);
        Assert.Contains("Radar", clienteImportado.Tags);
        Assert.Contains("Casa de Carnes", clienteImportado.Tags);
        Assert.Contains("Franca", clienteImportado.Tags);
    }

    [Fact]
    public async Task FluxoCompletoTriagem_SalvarFiltrarAtualizarStatusConverterEmClienteEExcluir()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new ProspeccaoController(db), usuarioId: 1);

        // 1. Salvar na Triagem
        var salvarRes = Assert.IsType<OkObjectResult>(await controller.SalvarTriagem(new ImportarLoteDto
        {
            NegocioId = 1,
            Leads = new List<LeadComercioDto>
            {
                new() { Nome = "Açougue do Bairro", Telefone = "(16) 99333-4444", Cidade = "Franca", Categoria = "Açougue", Avaliacao = 4.8, TotalAvaliacoes = 120 },
                new() { Nome = "Mercado Central", Telefone = "(16) 99444-5555", Cidade = "Franca", Categoria = "Supermercado" }
            }
        }));
        using (var docSalvar = TestHelpers.SerializarParaJson(salvarRes.Value))
        {
            Assert.Equal(2, docSalvar.RootElement.GetProperty("salvos").GetInt32());
            Assert.Equal(0, docSalvar.RootElement.GetProperty("ignorados").GetInt32());
        }

        // Reenvio duplicado deve ignorar
        var salvarDuplicado = Assert.IsType<OkObjectResult>(await controller.SalvarTriagem(new ImportarLoteDto
        {
            NegocioId = 1,
            Leads = new List<LeadComercioDto>
            {
                new() { Nome = "Açougue do Bairro", Telefone = "(16) 99333-4444", Cidade = "Franca", Categoria = "Açougue" }
            }
        }));
        using (var docDup = TestHelpers.SerializarParaJson(salvarDuplicado.Value))
        {
            Assert.Equal(0, docDup.RootElement.GetProperty("salvos").GetInt32());
            Assert.Equal(1, docDup.RootElement.GetProperty("ignorados").GetInt32());
        }

        // 2. Listar Triagem
        var listarRes = Assert.IsType<OkObjectResult>(await controller.ObterTriagem(1));
        var leadsTriagem = Assert.IsType<List<LeadTriagem>>(listarRes.Value);
        Assert.Equal(2, leadsTriagem.Count);
        Assert.All(leadsTriagem, l => Assert.Equal("Novo", l.Status));

        var leadAcougue = leadsTriagem.First(l => l.Nome == "Açougue do Bairro");
        var leadMercado = leadsTriagem.First(l => l.Nome == "Mercado Central");

        // 3. Atualizar status para "Contatado" -> deve preencher DataUltimoContato
        var statusRes = Assert.IsType<OkObjectResult>(await controller.AtualizarStatusTriagem(leadAcougue.Id, new AtualizarStatusLeadDto
        {
            Status = "Contatado",
            Observacoes = "Enviado flyer pelo WhatsApp"
        }));
        var leadAtualizado = Assert.IsType<LeadTriagem>(statusRes.Value);
        Assert.Equal("Contatado", leadAtualizado.Status);
        Assert.Equal("Enviado flyer pelo WhatsApp", leadAtualizado.Observacoes);
        Assert.NotNull(leadAtualizado.DataUltimoContato);

        // 4. Converter Lead em Cliente Oficial
        var convRes = Assert.IsType<OkObjectResult>(await controller.ConverterLeadEmCliente(leadAcougue.Id));
        Assert.NotNull(convRes.Value);

        var leadAposConv = await db.LeadsTriagem.FindAsync(leadAcougue.Id);
        Assert.Equal("Convertido", leadAposConv!.Status);

        var clientesNaCarteira = await db.Clientes.Where(c => c.NegocioId == 1).ToListAsync();
        Assert.Single(clientesNaCarteira);
        Assert.Equal("Açougue do Bairro", clientesNaCarteira[0].Nome);
        Assert.Equal("16993334444", clientesNaCarteira[0].Celular);
        Assert.Contains("Convertido", clientesNaCarteira[0].Tags);

        // Converter novamente deve ser idempotente (não duplicar cliente)
        await controller.ConverterLeadEmCliente(leadAcougue.Id);
        Assert.Single(await db.Clientes.Where(c => c.NegocioId == 1).ToListAsync());

        // 5. Excluir lead da triagem
        var delRes = Assert.IsType<OkObjectResult>(await controller.ExcluirLeadTriagem(leadMercado.Id));
        Assert.NotNull(delRes.Value);
        Assert.Null(await db.LeadsTriagem.FindAsync(leadMercado.Id));
    }

    [Fact]
    public async Task SalvarTriagemEImportarLote_DevemRetornarBadRequestQuandoListaVazia()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new ProspeccaoController(db), usuarioId: 1);

        Assert.IsType<BadRequestObjectResult>(await controller.SalvarTriagem(new ImportarLoteDto { NegocioId = 1, Leads = new() }));
        Assert.IsType<BadRequestObjectResult>(await controller.ImportarLote(new ImportarLoteDto { NegocioId = 1, Leads = new() }));
    }
}
