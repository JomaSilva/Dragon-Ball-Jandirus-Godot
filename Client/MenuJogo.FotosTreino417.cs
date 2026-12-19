#if DEBUG
using Godot;
using Jandirus.Core.Magic;
using Jandirus.Core.Skills;
using Servidor = Jandirus.Server.GameServer;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

public partial class GameClient
{
	// (2026-12-16, o pedido 417) Mesmo menu e mesmos avisos da leitura de rede, sem enviar desejos.
	internal void ExibirTreinoDragao417(MenuDoDragao? menu, bool abrir)
	{
		if (!abrir) DragaoFoiEmbora?.Invoke(QualDragao.Comum);
		MenuDoDragao = menu;
		if (!abrir) return;
		MenuDoDragaoMudou?.Invoke();
		MenuDoDragaoPediuAbrir?.Invoke();
	}
}

public partial class MenuDeDesejos
{
	internal void RolarNoTreino417(string id)
	{
		var linha = Cartoes("linha").First(c => c.GetMeta("linha").AsString() == id);
		_rolagem.EnsureControlVisible(linha);
	}
}

public partial class MenuJogo
{
	// (2026-12-16, o pedido 417) So a copia local do livro recebe os pre-requisitos. A compra e a confirmacao dos desejos nunca sao acionadas.
	private async Tarefa FotosTreino417(GameClient cli, Func<string, Tarefa> foto)
	{
		if (Servidor.Instance is not { } srv || MenuDeDesejos.Instancia is not { } janela)
			throw new InvalidOperationException("Palco de treino indisponivel.");
		async Tarefa Pausa() => await ToSignal(GetTree().CreateTimer(.2), SceneTreeTimer.SignalName.Timeout);
		async Tarefa Desejo(bool namek)
		{
			string chave = namek ? "vigor_namek" : "vigor_terra";
			string nome = namek ? "porunga" : "terra";
			var menuAnterior = cli.MenuDoDragao;
			try
			{
				cli.ExibirTreinoDragao417(srv.FotoDragaoTreino417(cli.LocalId, namek), true);
				await Pausa();
				janela.RolarNoTreino417(chave);
				await foto("desejos-" + nome);
				if (!janela.ApertarLinha(chave) || janela.EtapaDeTeste != "Confirmar")
					throw new InvalidOperationException("Desejo indisponivel: " + chave);
				await foto("desejo-" + nome);
			}
			finally { cli.ExibirTreinoDragao417(menuAnterior, false); }
		}

		if (Visible) Fechar();
		await Desejo(false);
		await Desejo(true);
		await Pausa();

		string busca = _busca.Text;
		string arvore = _arvoreAberta;
		string aba = _aba;
		bool mundo = _aberto412;
		int pagina = _pagina412;
		var anterior = cli.Ofertas412;
		try
		{
			var tecnica = Catalogo()?.Get(Treino417.Despertar) ?? throw new InvalidOperationException("Magia ausente.");
			_busca.Text = "";
			_aberto412 = false;
			Abrir();
			IrPara("Learning");
			_livro.Dar("/datum/skill/Magic_Unleashed");
			_livro.Dar("/datum/skill/Magic_Workout");
			_livro.MarcosLivres = 6;
			_livro.MarcosTotais = 13;
			var magia = new EstadoDeArvore { Path = Treino417.Raiz, Tier = 4, Investido = 3, ProximoTier = 5, ProximoInvestir = 4 };
			_livro.CarregarEstado(cli.SkillsDestravadas.Append(Treino417.Raiz), cli.SkillsArvores.Where(a => a.Path != Treino417.Raiz).Append(magia));
			_arvoreAberta = Treino417.Raiz;
			_assinaturas.Remove("Learning");
			Redesenhar();
			await Pausa();
			var cartao = _conteudo.FindChildren("*", "PanelContainer", true, false).OfType<PanelContainer>()
				.First(c => c.IsVisibleInTree() && c.HasMeta("path") && c.GetMeta("path").AsString() == tecnica.Path);
			_rolagemDaPagina.EnsureControlVisible(cartao);
			await foto("magia-arvore");
			AbrirFicha(tecnica);
			await foto("magia-despertar");
			FecharFicha();
			SincronizarLivro();
			_assinaturas.Remove("Learning");

			_aberto412 = true;
			_pagina412 = 0;
			IrPara("World");
			async Tarefa Rival(string nome, bool pacto, bool retirar)
			{
				cli.ReceberMundo412(srv.FotoPactoTreino417(cli.LocalId, pacto, retirar));
				Reabrir412();
				await Pausa();
				_rolagemDaPagina.ScrollVertical = 4000;
				await foto(nome);
			}
			await Rival("rival-convite", false, false);
			await Rival("rival-pacto", true, false);
			await Rival("magia-retirada", true, true);
		}
		finally
		{
			Fechar();
			SincronizarLivro();
			_aba = aba;
			_arvoreAberta = arvore;
			_busca.Text = busca;
			_aberto412 = mundo;
			_pagina412 = pagina;
			cli.Ofertas412 = anterior;
			_assinaturas.Remove("Learning");
			_assinaturas.Remove("World");
		}
	}
}
#endif
