#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-23, o pedido 481) O que a revisao do codigo achou nas telas e na rede. Cada familia roda com o defeito ligado e com ele desligado.
internal partial class RoboDasTelas481
{
	// O tamanho da frase do Enma, que e a mais comprida (`GameServer.FraseDaReencarnacao`).
	private const string FraseDoEnma = "Enma Daioh: \"Uma alma que escolhe recomeçar... que assim seja. Vá -- renasça. Você vai renascer com um potencial muito maior.\" "
		+ "Maximiliano Son Kakaroto se foi.";   // um nome de 24 letras, o maior que se aceita
	private const string FraseDoAlto = FraseDoEnma + "\nNeste servidor a raça é sorteada: você nasceu Saiyajin (Low-Class).";

	private async Tarefa RevisaoDaCriacao(CreationScreen t)
	{
		string[] gi = [Roupas + "Clothes_TurtleSuit.tres"];
		foreach (bool defeito in new[] { true, false })
		{
			CreationScreen.AnuncioNaoSaiDeTeste = defeito;
			t.Reabrir(FraseDoAlto);
			var fora = new List<string>();
			int paginas = 0;
			foreach (string raca in defeito ? ["Human"] : t.Racas481DeTeste)
			{
				t.Montar481DeTeste(raca, "Male", 0, "Goku", 18, "QUEM É VOCÊ?", []);
				foreach (string etapa in t.Etapas481DeTeste)
				{
					t.Montar481DeTeste(raca, "Male", 0, "Goku", 18, etapa, etapa == "ROUPA" ? gi : []);
					await Quadros(3);
					paginas++;
					Rect2 painel = t.Painel481DeTeste, janela = GetViewport().GetVisibleRect();
					if (!janela.Encloses(painel)) fora.Add($"{raca} {etapa} {painel.Position.Y:0}..{painel.End.Y:0}");
				}
			}
			Prova(defeito ? fora.Any(f => f.Contains("APARÊNCIA")) : fora.Count == 0 && paginas > 40,
				$"R1 com o anuncio no alto, defeito {defeito}: {fora.Count} de {paginas} paginas passam da janela; {string.Join("; ", fora.Take(6))}");
		}
		CreationScreen.AnuncioNaoSaiDeTeste = false;
		t.Montar481DeTeste("Human", "Male", 0, "Goku", 18, "APARÊNCIA", []);
		await Quadros(6);
		await Foto("15-humano-com-anuncio");

		// ---- na primeira etapa ele fica: quem volta com a raca sorteada comeca pelo berco, que tambem nao cabe com ele ----
		foreach (bool defeito in new[] { true, false })
		{
			t.AlturaDoBerco481DeTeste = defeito ? 320 : 290;
			var fora = new List<string>();
			string[] racas = defeito ? ["Human"] : t.Racas481DeTeste;
			foreach (string raca in racas)
			{
				t.Reabrir(FraseDoEnma, raca, Jandirus.Core.Races.CharacterDraft.EscolhasDeClasse(raca).LastOrDefault() ?? "");
				await Quadros(3);
				Rect2 painel = t.Painel481DeTeste, janela = GetViewport().GetVisibleRect();
				if (!janela.Encloses(painel) || t.AnuncioDeTeste.Length == 0)
					fora.Add($"{raca} {t.Etapas481DeTeste[0]} {painel.Position.Y:0}..{painel.End.Y:0} anuncio {t.AnuncioDeTeste.Length} letras");
			}
			Prova(defeito ? fora.Count == 1 : fora.Count == 0 && racas.Length > 5,
				$"R1b a primeira etapa com a raca sorteada, defeito {defeito}: {fora.Count} de {racas.Length} fora da janela ou sem anuncio; "
				+ string.Join("; ", fora.Take(6)));
			if (!defeito) await Foto("16-berco-com-anuncio");
		}
		t.Reabrir();

		foreach (bool defeito in new[] { true, false })
		{
			CreationScreen.JovemSoNaPreviaDeTeste = defeito;
			t.Montar481DeTeste("Human", "Male", 0, "Goku", 12, "ROUPA", gi);
			string folha = t.CorpoNasCoresDaRoupa481DeTeste();
			Prova(folha == (defeito ? "A41" : "J41"), $"R2 cores da roupa de quem tem 12 anos, defeito {defeito}: corpo {folha}");
		}
		CreationScreen.JovemSoNaPreviaDeTeste = false;

		foreach (bool defeito in new[] { true, false })
		{
			CreationScreen.CoresFicamDeTeste = defeito;
			t.Montar481DeTeste("Human", "Male", 0, "Goku", 18, "APARÊNCIA", []);
			int casa = Enumerable.Range(0, PaletaCorpo481.Casas).First(PaletaCorpo481.Da(t.Cores481DeTeste.Boneco.FolhaDoCorpoDeTeste)!.Pinta);
			t.Cores481DeTeste.Grade.Pintar(casa, new Rgb(220, 30, 40));
			bool pintou = t.Rascunho481DeTeste.CorDoCorpo481(casa) != null;
			t.Reabrir();
			bool ficou = t.Rascunho481DeTeste.CorDoCorpo481(casa) != null;
			Prova(pintou && ficou == defeito, $"R3 cor da criacao cancelada, defeito {defeito}: pintou {pintou}, ficou na seguinte {ficou}");
		}
		CreationScreen.CoresFicamDeTeste = false;
	}

	private async Tarefa RevisaoDoMenu(GameServer srv, int eu)
	{
		// ---- o bebe pinta o corpo em que ele vai crescer, e a roupa que ele vai vestir ----
		srv.Palco481_Eu(eu, "Human", "Male", 0, Ficha(0, "Goku", "Clothes_TurtleSuit"));
		srv.Palco481_Bebe(eu, true);
		bool bebe = await Ate(() => Folha(eu).Length == 0 && World.Instancia!.MeuCorpo481(false)?.Ap.Bebe == true, 6);
		foreach (bool defeito in new[] { true, false })
		{
			TelaDeCoresCorpo481.BebeNaPreviaDeTeste = defeito;
			TelaDeCoresCorpo481.Instancia!.Abrir();
			await Quadros(4);
			string previa = TelaDeCoresCorpo481.Instancia.PreviaDeTeste.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
			Prova(bebe && TelaDeCoresCorpo481.Aberta && previa == (defeito ? "" : "J41"),
				$"R4 cores do corpo de um bebe {bebe}, defeito {defeito}: a previa mostra '{previa}'");
			if (!defeito) await Foto("24-cores-do-bebe");
			TelaDeCoresCorpo481.Instancia.Fechar();

			TelaDeCoresRoupa470.Instancia!.Abrir();
			await Quadros(4);
			CharacterVisual boneco = TelaDeCoresRoupa470.Instancia.PreviaDeTeste;
			string corpo = boneco.FolhaDoCorpo?.GetMeta("g480", "").AsString() ?? "";
			bool veste = boneco.CamadasDeTeste().Any(c => c.Sprite.IsVisibleInTree() && c.Sprite.GetMeta("src", "").AsString().Contains("Clothes_TurtleSuit"));
			Prova(corpo == (defeito ? "" : "J41") && veste == !defeito, $"R4b cores da roupa de um bebe, defeito {defeito}: corpo '{corpo}', a peca aparece {veste}");
			if (!defeito) await Foto("25-roupa-do-bebe");
			TelaDeCoresRoupa470.Instancia.Fechar();
		}
		srv.Palco481_Bebe(eu, false);

		// ---- o Neo Tuffle anda na folha do Baby e nao tem corpo pra pintar ----
		srv.Palco481_Eu(eu, "Human", "Male", 25, Ficha(0, "Goku"));
		srv.Palco481_Tuffle(eu, true);
		bool tuffle = await Ate(() => World.Instancia!.MinhaRoupa470()?.Ap.CorpoDoTuffle == true, 6);
		TelaDeCoresCorpo481.TufflePintaDeTeste = true;
		bool antes = World.Instancia!.MeuCorpo481(false) != null;
		TelaDeCoresCorpo481.TufflePintaDeTeste = false;
		Prova(tuffle && antes && World.Instancia!.MeuCorpo481(false) == null, $"R5 o Neo Tuffle {tuffle} nao recebe o painel; com o defeito {antes}");
		srv.Palco481_Tuffle(eu, false);
		await Ate(() => World.Instancia!.MeuCorpo481(false) != null, 6);
	}

	private async Tarefa RevisaoNoMundo(GameServer srv, GameClient cli, int eu, Vec2 chao)
	{
		_chao = chao;
		int a = srv.Palco481_Corpo(eu, Em(3), "Human", "Male", 30, Ficha(0, "Goku", "Clothes_TurtleSuit"), Facing.East);
		srv.Palco481_Por(eu, Em(8), Facing.South);
		await Ate(() => Folha(a).Length > 0, 8);
		await Enquadrar(new Vec2(chao.X + 176, chao.Y), 3.4f);
		await Segundos(0.6);

		// ---- eu, arremessado no meio do meu golpe, pouso de pe ----
		var meuCorpo = (LocalPlayer)World.Instancia!.CorpoDeTeste(eu)!;
		foreach (bool defeito in new[] { true, false })
		{
			LocalPlayer.VooFicaNoPousoDeTeste = defeito;
			srv.Palco481_Por(eu, Em(7), Facing.South);
			await Segundos(0.6);
			meuCorpo.PosarDeGolpe(2);
			srv.Palco481_Arremesso(eu, new Vec2(1, 0), 3);
			bool voei = await Ate(() => Pose(eu).StartsWith("flight"), 1);
			await Ate(() => !srv.Palco481_NoAr(eu), 2);
			await Segundos(0.25);
			int voando = await Contar(0.5, () => Pose(eu).StartsWith("flight"));
			string noChao = Pose(eu), guarda = Teclas.NomeNoMotor("guard");
			Input.ActionPress(guarda);
			await Segundos(0.25);
			string defesa = Pose(eu);
			Input.ActionRelease(guarda);
			await Segundos(0.1);
			meuCorpo.GolpeDoServidor(meuCorpo.Position + new Vector2(T, 0));
			await Quadros(2);
			string tecnica = Pose(eu);
			Prova(voei && meuCorpo.RecarregandoGolpeDeTeste && (defeito ? voando > 5 : voando == 0),
				$"R6 pousei no meio do golpe, defeito {defeito}: {voando} quadros em pose de voo no chao, {noChao}");
			Prova(defesa.StartsWith("block") == !defeito && (Familia(tecnica).Length > 0) == !defeito,
				$"R6b a guarda e a tecnica logo depois do pouso, defeito {defeito}: {defesa}, {tecnica}");
			await Segundos(1.4);
		}
		LocalPlayer.VooFicaNoPousoDeTeste = false;

		// ---- o outro, arremessado no meio do golpe dele, nao soca o vazio ao pousar: pelo soco, pelo tiro e pelo feixe ----
		foreach (string porta in new[] { "soco", "tiro", "feixe" })
		foreach (bool defeito in new[] { true, false })
		{
			GameServer.GolpeVoltaNoPousoDeTeste = defeito;
			srv.Palco481_Por(a, Em(1), Facing.East);
			await Segundos(0.8);
			srv.Palco481_Golpe(a, 0, pesado: true);
			bool golpeou = await Ate(() => Familia(Pose(a)).Length > 0, 1);
			bool voou;
			if (porta == "feixe")
				voou = await Contar(0.3, () => { srv.Palco481_Tiro(a, new Vec2(1, 0), feixe: true); return Pose(a).StartsWith("flight"); }) > 3;
			else
			{
				if (porta == "tiro") srv.Palco481_Tiro(a, new Vec2(1, 0), feixe: false); else srv.Palco481_Arremesso(a, new Vec2(1, 0), 2);
				voou = await Ate(() => Pose(a).StartsWith("flight"), 1);
			}
			await Ate(() => !srv.Palco481_NoAr(a), 2);
			long resta = srv.Palco481_RestoDoGolpe(a);
			await Ate(() => !Pose(a).StartsWith("flight"), 1);
			int soco = await Contar(0.6, () => Familia(Pose(a)).Length > 0);
			Prova(golpeou && voou && resta > 100 && (defeito ? soco > 3 : soco == 0),
				$"R7 o outro, levado por {porta}, pousou com {resta} ms do golpe por correr, defeito {defeito}: {soco} quadros golpeando o vazio");
			await Segundos(0.8);
		}
		GameServer.GolpeVoltaNoPousoDeTeste = false;

		// ---- e a tecnica que ele da logo depois do pouso aparece inteira, a que soca e a que gira ----
		int apanha = srv.Palco481_Corpo(eu, Em(9), "Human", "Male", 30, Ficha(0, "Goku", "Clothes_TurtleSuit"), Facing.West);
		await Ate(() => Folha(apanha).Length > 0, 8);
		foreach (bool giro in new[] { false, true })
		foreach (bool defeito in new[] { true, false })
		{
			GameServer.TecnicaHerdaOCortadoDeTeste = defeito;
			srv.Palco481_Por(a, Em(1), Facing.East);
			await Segundos(0.8);
			srv.Palco481_Golpe(a, 0, pesado: true);
			await Ate(() => Familia(Pose(a)).Length > 0, 1);
			srv.Palco481_Arremesso(a, new Vec2(1, 0), 1);
			await Ate(() => Pose(a).StartsWith("flight"), 1);
			await Ate(() => !srv.Palco481_NoAr(a) && !Pose(a).StartsWith("flight"), 2);
			long resta = srv.Palco481_RestoDoGolpe(a);
			srv.Palco481_Tecnica(a, apanha, giro);
			int quadros = await Contar(0.3, () => Familia(Pose(a)).Length > 0);
			Prova(resta > (giro ? Protocol.GiroMs : Protocol.AttackPoseMs) + 60 && (defeito ? quadros < 6 : quadros > 8),
				$"R7b {(giro ? "o giro dado" : "a tecnica dada")} com {resta} ms do golpe cortado por correr, defeito {defeito}: {quadros} quadros de golpe");
			await Segundos(0.8);
		}
		GameServer.TecnicaHerdaOCortadoDeTeste = false;

		// ---- o embate e o saco de pancada: o mesmo golpe em todas as telas, e nunca o mesmo duas vezes seguidas ----
		string[] familias = ["attack", "lpunch", "kick", "lkick"];
		foreach (bool saco in new[] { false, true })
		foreach (bool defeito in new[] { true, false })
		{
			GameServer.GolpeMudoDeTeste = defeito;
			srv.Palco481_Por(a, Em(4), Facing.East);
			srv.Palco481_Por(eu, Em(5), Facing.West);
			if (saco) { srv.Palco481_Por(eu, Em(8), Facing.South); srv.Palco481_Saco(a, true); }
			await Segundos(0.6);
			var vistos = new List<string>();
			int diferentes = 0;
			for (int k = 0; k < 7; k++)
			{
				if (saco) srv.Palco481_Golpe(a, 0); else srv.Palco481_Vislumbre(eu, a);
				await Ate(() => Familia(Pose(a)).Length > 0, 0.6);
				await Segundos(0.1);
				string dele = Familia(Pose(a));
				vistos.Add(dele);
				if (dele != familias[srv.Palco481_GolpeDe(a)]) diferentes++;
				if (!saco && Familia(Pose(eu)) != familias[srv.Palco481_GolpeDe(eu)]) diferentes++;
				await Ate(() => Familia(Pose(a)).Length == 0 && Familia(Pose(eu)).Length == 0, 1.2);
				await Segundos(0.2);
			}
			int iguais = vistos.Zip(vistos.Skip(1)).Count(p => p.First == p.Second);
			Prova(defeito ? iguais > 0 : iguais == 0 && diferentes == 0 && vistos.All(v => v.Length > 0),
				$"R8 {(saco ? "saco de pancada" : "vislumbre do embate")}, defeito {defeito}: {string.Join(' ', vistos)}; {iguais} repetidos, "
				+ $"{diferentes} diferentes do servidor");
			if (saco) srv.Palco481_Saco(a, false);
		}
		GameServer.GolpeMudoDeTeste = false;

		// ---- o golpe que vem na tecla nao usa a perna que falta ----
		foreach (bool defeito in new[] { true, false })
		{
			GameServer.GolpeSemConferirDeTeste = defeito;
			var saiu = Enumerable.Range(0, 40).Select(_ => (int)srv.Palco481_GolpeAceitoSemPernas(a)).Distinct().Order().ToArray();
			Prova(defeito ? saiu.SequenceEqual([2]) : saiu.SequenceEqual([0, 1]), $"R9 chute pedido sem as pernas, defeito {defeito}: vira {string.Join(' ', saiu)}");
		}
		GameServer.GolpeSemConferirDeTeste = false;
		srv.Palco481_Limpar();
		await Segundos(0.5);

		// ---- o Freeza de saga e o mesmo desenho vivo, morto, no retrato da chegada e na lista da mente ----
		foreach (bool defeito in new[] { true, false })
		{
			GameServer.FreezaSemMarcaDeTeste = defeito;
			int f = srv.Palco481_Npc(eu, "freeza_namek", Em(4), Facing.South);
			await Ate(() => Boneco(f)?.FolhaDoCorpo != null, 10);
			string vivo = Folha(f);
			GameClient.ChegadaDeChefe? chegada = null;
			void Chegou(GameClient.ChegadaDeChefe c) => chegada = c;
			cli.ChefeChegou += Chegou;
			srv.Palco481_Chegada(f);
			await Ate(() => chegada != null, 3);
			cli.ChefeChegou -= Chegou;
			if (!defeito) { await Segundos(2); await Foto("46-chegada-do-freeza"); }
			await Segundos(CenaDaChegada.Duracao);
			bool chegou = false;
			void Abriu(bool abrir) => chegou |= abrir;
			cli.OponentesDaMenteMudaram += Abriu;   // a lista de antes continua guardada: so vale a que chega agora
			srv.Palco481_FotoNaMente(eu, "freeza_namek");
			await Ate(() => chegou, 3);
			cli.OponentesDaMenteMudaram -= Abriu;
			bool naMente = cli.OponentesDaMente.FirstOrDefault(o => o.Id == "freeza_namek").Foto?.Freeza480 == true;
			srv.Palco481_FecharAMente(eu);
			int morto = srv.Palco481_Morte(f);
			await Ate(() => Boneco(morto)?.FolhaDoCorpo != null, 8);
			await Segundos(0.6);
			if (!defeito) await Foto("47-freeza-caido");
			string conta = $"vivo {vivo}, morto {Folha(morto)}, chegada {chegada?.Visual.Freeza480}, mente {naMente}";
			Prova(defeito ? vivo.Length == 0 && Folha(morto).Length == 0 && chegada?.Visual.Freeza480 == false && !naMente
				: vivo.Length > 0 && Folha(morto) == vivo && chegada?.Visual.Freeza480 == true && naMente, $"R10 o Freeza de saga, defeito {defeito}: {conta}");
			srv.Palco481_Limpar();
			await Segundos(0.6);
		}
		GameServer.FreezaSemMarcaDeTeste = false;

		// ---- a Vovo Uranai, com as pecas do jogo, de frente ----
		var (vovo, onde, semMente) = srv.Palco481_Vovo(eu);
		srv.Palco481_Por(eu, new Vec2(onde.X - 3 * T, onde.Y), Facing.East);   // do lado de dentro da casa: a leste dela e a parede, e entre os dois o posto
		await Ate(() => Folha(vovo).Length > 0, 10);
		await Enquadrar(onde, 3.4f);
		Vector2 posto = World.Instancia!.CorpoDeTeste(vovo)?.Position ?? Vector2.Zero;
		int mexeu = await Contar(6, () => Pose(vovo) != "default_south" || World.Instancia!.CorpoDeTeste(vovo)?.Position != posto);
		var veste = Boneco(vovo)?.CamadasDeTeste().Where(c => c.Sprite.Visible).Select(c => c.Sprite.GetMeta("src", "").AsString().GetFile()).ToArray() ?? [];
		Prova(Folha(vovo) == "A40" && semMente && mexeu == 0 && veste.Contains("Marisa Hat.tres") && veste.Contains("Clothes_HoodlessCloak.tres"),
			$"R11 a Vovo Uranai: corpo {Folha(vovo)}, {Pose(vovo)}, sem mente {semMente}, {mexeu} quadros fora de frente em 6 s, {string.Join(", ", veste)}");
		await Foto("48-vovo-uranai");
		await OPostoAoLado("R11", cli, vovo, onde);
		var (outra, _, outraSemMente) = srv.Palco481_Vovo(eu, comMente: true);
		srv.Palco481_Limpar();
		Prova(outra != 0 && !outraSemMente, $"R11 com a mente de cidadao no lugar a mesma pergunta reprova: nasceu {outra != 0}, sem mente {outraSemMente}");

		// ---- quem nada de guarda erguida, na folha antiga, continua nadando ----
		var lago = srv.Palco481_Lago(eu);
		if (lago is { } l)
		{
			srv.Palco481_Por(eu, l.Margem, Facing.South);
			int n = srv.Palco481_Corpo(eu, l.Agua, "Demon", "Male", 30, Ficha(3, "Bald"), Facing.South);
			foreach (bool defeito in new[] { true, false })
			{
				RemotePlayer.GuardaNoLagoDeTeste = defeito;
				srv.Palco481_Por(n, l.Agua, Facing.South);
				srv.Palco481_Guarda(n, false);
				srv.Palco481_Nadar(n);
				bool nadou = await Ate(() => Pose(n).StartsWith("flight"), 8);
				srv.Palco481_Guarda(n, true);
				await Segundos(0.4);
				Prova(nadou && Folha(n).Length == 0 && Pose(n).StartsWith("flight") == !defeito, $"R12 nadando de guarda erguida, defeito {defeito}: {Pose(n)}");
			}
			RemotePlayer.GuardaNoLagoDeTeste = false;
			srv.Palco481_Limpar();
		}
		else Prova(false, "R12 nenhuma agua perto do berco");
		srv.Palco481_Por(eu, new Vec2(chao.X + 5 * T, chao.Y - 3 * T), Facing.South);   // de volta ao canto, fora das fotos que vem depois
		await Segundos(0.6);
	}

	// ---- os outros dois guias de viagem tambem estao a vista ----
	private async Tarefa OsGuiasNoAlem(GameClient cli, GameServer srv, int eu)
	{
		foreach (bool ceu in new[] { false, true })
		{
			srv.Palco481_AoAlem(eu, ceu);
			string zona = ceu ? Alem.ZonaDoCeu : Alem.ZonaDoOutroMundo;
			bool cheguei = await Ate(() => cli.Zone.Name == zona && TelaDeCarregamento.Instancia?.NoAr != true && World.Instancia?.CorpoDeTeste(eu) != null, 40);
			await Segundos(1);
			var (guia, onde, _) = srv.Palco481_Vovo(eu);
			bool vestiu = await Ate(() => Boneco(guia)?.FolhaDoCorpo != null, 10);
			await Enquadrar(onde, 3.4f);
			await Segundos(1);
			await Foto(ceu ? "49-kai-do-ceu" : "49-vovo-no-outro-mundo");
			Prova(cheguei && vestiu, $"R13 cheguei em {zona} e o guia esta vestido: {Folha(guia)}");
			await OPostoAoLado($"R13 {zona}", cli, guia, onde);
		}
	}

	/// <summary>O posto de viagem ao lado do guia, e a cabeca dele a vista. A regua e a mesma cabeca com o posto por cima, como era (o cabelo e sorteado).</summary>
	private async Tarefa OPostoAoLado(string prova, GameClient cli, int guia, Vec2 onde)
	{
		bool PostoEm(float dx) => cli.Aparencia412?.Pontos.Any(p => p.Tipo == 20 && Math.Abs(p.Lugar.X - onde.X - dx) < 1 && Math.Abs(p.Lugar.Y - onde.Y) < 1) == true;
		bool aoLado = await Ate(() => PostoEm(-T), 6), porCima = false;
		int cabeca = await CabecaAVista(guia), coberta = 0;
		GameServer.PostoNaFrenteDeTeste = true;
		try { porCima = await Ate(() => PostoEm(0), 6); await Quadros(3); coberta = await CabecaAVista(guia); }
		finally { GameServer.PostoNaFrenteDeTeste = false; }
		await Ate(() => PostoEm(-T), 6);
		Prova(aoLado && porCima && cabeca > 600 && coberta * 2 < cabeca,
			$"{prova} o posto ao lado do guia {aoLado}: {cabeca} pontos da cabeca a vista; com o posto por cima, como era, {coberta}");
	}

	/// <summary>Quantos pontos da cabeca deste corpo aparecem: os que mudam na tela quando ele some. Perto de zero, algo do mapa o cobre. O ponto que ja
	/// mudava com ele de pe (a arte do posto se mexe) nao conta.</summary>
	private async System.Threading.Tasks.Task<int> CabecaAVista(int id)
	{
		if (Boneco(id) is not { } boneco) return 0;
		Transform2D t = boneco.GetGlobalTransformWithCanvas();
		float z = t.X.X;
		var area = new Rect2I((int)(t.Origin.X - 10 * z), (int)(t.Origin.Y - 18 * z), (int)(20 * z), (int)(14 * z));
		async System.Threading.Tasks.Task<Image> Recorte()
		{
			await Quadros(3);
			await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			using Image tela = GetViewport().GetTexture().GetImage();
			return tela.GetRegion(area);
		}
		using Image com = await Recorte();
		using Image depois = await Recorte();
		boneco.Visible = false;
		using Image sem = await Recorte();
		boneco.Visible = true;
		int n = 0;
		for (int x = 0; x < area.Size.X; x++)
			for (int y = 0; y < area.Size.Y; y++)
				if (com.GetPixel(x, y) == depois.GetPixel(x, y) && com.GetPixel(x, y) != sem.GetPixel(x, y)) n++;
		return n;
	}

	private async System.Threading.Tasks.Task<int> Contar(double segundos, Func<bool> cond)
	{
		int n = 0;
		for (ulong fim = Time.GetTicksMsec() + (ulong)(segundos * 1000); Time.GetTicksMsec() < fim; )
		{
			await Quadros(1);
			if (cond()) n++;
		}
		return n;
	}
}
#endif
