using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA DOS VILOES AVULSOS (`--vilaoteste`) -- o item 12 do playtest de 2026-10-10: *"de tempos em tempos
/// aparecem no planeta NPCs viloes; derrotar ou matar da karma positivo. Versao minima: intervalo aleatorio,
/// spawn em local valido, aviso para os jogadores do planeta, despawn depois de um tempo, limite de eventos
/// simultaneos, forca e karma configuraveis. Padrao: o karma vai para quem derrotou ou matou. Mantenha
/// separado do sistema de sagas."*
///
/// No PRIMEIRO LOGIN, e hospedando: "planeta com gente" e "quem derrotou" pedem um JOGADOR, e jogador e corpo
/// com `Peer` -- o do host. O segundo planeta com gente e um corpo forjado com o `Peer` do host emprestado
/// (devolvido no fim). Tudo passa pelas funcoes de producao: o relogio e o `TickDosViloes`, o nascimento e o
/// `NascerNpc` do molde de verdade, e a derrota entra pelo funil unico (`AoPerderALuta`).
///
/// Os defeitos injetados: o premio pago de novo a cada queda (`VilaoPagaDeNovoDeTeste`) e o vilao sem zeni
/// (`VilaoNaoPagaZeniDeTeste`); e (2026-10-23, familias 27) a forca pela media do SERVIDOR no lugar da do planeta
/// (`VilaoPelaMediaDoServidorDeTeste`) e o vilao de mundo gerado sem raca (`VilaoAvulso.ForasteiroSemRacaDeTeste`).
/// (2026-12-11, o pedido 365) A familia 12: o vilao nunca nasce dentro de base de jogador (a caixa dos blocos de qualquer conta, mais
/// 4 tiles) -- uma base de verdade erguida pelo `GuardarBloco` (so a lista: nada no mapa, nada no disco) na conta `bancada_vilao_base`,
/// e o `LugarDeVilao` de producao; o defeito injetado e o vilao que volta a nascer dentro (`VilaoNasceNaBaseDeTeste`). SEM REGUA: a
/// linha do log do "nenhum lugar fora de base" e o minuto entre duas delas.
///
///     Godot --headless --path . --host --rede 7999 --vilaoteste --raca Human --conta bancada_vilao --nome Heroi
/// </summary>
public partial class GameServer
{
	private bool _vilaoDeTeste;

	// (2026-12-15, o pedido 393) Medir as duas plantas antes de limpar as aberturas da bancada.
	private void ProvarBairros(Action<string, bool, string> checa)
	{
		string[] zonas = ["Earth", "Vegeta", "Icer", "Makyo_Star", "Arlia"];
		int[] totais = [205, 160, 90, 103, 103];
		// (2026-12-15, o pedido 393) Conferir a expansao em cada nucleo, inclusive nas ilhas menores.
		int[][] porCidade = [[56, 60, 41, 48], [59, 55, 46], [42, 48], [55, 48], [58, 45]];
		bool tamanho = true, separadas = true;
		// (2026-12-18, o pedido 445) Conferir a folha, o perfil e a mobilia em todas as casas da Terra.
		bool desenhos445 = true, curvas445 = true, quartos445 = true;
		int total445 = 0;
		// (2026-12-15, o pedido 393) As assinaturas sao das 661 portas da versao anterior da planta (ej1).
		ulong[] enderecos = [0xF2B2DCA875D7B81D, 0x04D2F82ED56A3F1B, 0x3226502A9C0321ED, 0x211AF54A6F3D9729, 0xEE2EBBD8F7E2CC49];
		bool entradas = true;
		bool formas = true, estilos = true, portas = true, internos = true, moveis = true, publicas = true, faces = true;
		bool desenho = Bairros.De("Namek").Count == 0, paredes = true, ruas = true, moradores = true;
		string detalhe = "";
		for (int i = 0; i < zonas.Length; i++)
		{
			var zona = ZoneKey.Premade(zonas[i]);
			if (MapaDaZonaOuCatalogo(zona) is not { } mapa || MapaDaVista(zona) is not { } vista) { desenho = false; continue; }
			var bairros = Bairros.De(zona.Name);
			int alvos = AlvosDaCidade(zona).Count();
			ulong endereco = 14695981039346656037UL;
			foreach (var xy in bairros.SelectMany(b => b.Casas).Select(c => c.Porta).OrderBy(p => p.X).ThenBy(p => p.Y))
				endereco = unchecked((endereco ^ (ulong)(xy.Y * 500 + xy.X)) * 1099511628211UL);
			portas &= endereco == enderecos[i];
			desenho &= bairros.Count >= 2 && alvos == totais[i];
			tamanho &= bairros.Select(b => b.Casas.Count).SequenceEqual(porCidade[i]);
			var plantas = new HashSet<(int, int)>();
			var asfalto = bairros.SelectMany(b => b.Estradas).ToHashSet();
			foreach (var b in bairros)
			{
				tamanho &= b.Casas.Count >= 40 && b.Casas.Max(c => c.X) - b.Casas.Min(c => c.X) >= 32
					&& b.Casas.Max(c => c.Y) - b.Casas.Min(c => c.Y) >= 32;
				foreach (var lote in b.Casas)
					for (int y = lote.Y; y < lote.Y + lote.Altura; y++)
						for (int x = lote.X; x < lote.X + lote.Largura; x++)
							separadas &= plantas.Add((x, y)) && !asfalto.Contains(y * mapa.Width + x);
			}
			detalhe += $"{zona.Name} {alvos}, ";
			foreach (var bairro in bairros)
			{
				var inicio = bairro.Estradas.First();
				var fila = new Queue<int>();
				var vistos = new HashSet<int> { inicio };
				fila.Enqueue(inicio);
				while (fila.TryDequeue(out int r))
				{
					ruas &= mapa.ServeDeChao(r % mapa.Width, r / mapa.Width);
					foreach (int proxima in new[] { r - 1, r + 1, r - mapa.Width, r + mapa.Width })
						if (bairro.Estradas.Contains(proxima) && vistos.Add(proxima)) fila.Enqueue(proxima);
				}
				ruas &= vistos.Count == bairro.Estradas.Count;
				var plantasDaRua = new HashSet<CidadeProcedural.Planta>();
				// (2026-12-18, o pedido 445) As duas larguras compartilham os mesmos 28 desenhos.
				bool terra445 = zona.Name == "Earth";
				var cupulas445 = new HashSet<int>();
				int anterior445 = 0;
				var telhados = new HashSet<TileVisual>();
				var fachadas = new HashSet<TileVisual>();
				foreach (var c in bairro.Casas)
				{
					ruas &= bairro.EhEstrada(c.Soleira.X, c.Soleira.Y);
					plantasDaRua.Add(c.Formato);
					var estilo = bairro.Fachadas![c.Material];
					var porta = c.Porta;
					portas &= _portasDoMapa.GetValueOrDefault(zona.Name)?.Any(d => (d.X, d.Y) == porta && Godot.FileAccess.FileExists(d.Arte)) == true;
					var rua = mapa.CentroDaCelula(porta.X, porta.Y + 1);
					entradas &= RegrasDeBloco.DoTerreno(mapa, rua, porta.X, porta.Y + 1, false) == RecusaDeBloco.Predio
						&& Jandirus.Core.Tech.Assentamento.DoLugar(mapa, rua, porta.X, porta.Y + 1, zona) == Jandirus.Core.Tech.RecusaDeAssento.LugarOcupado;
					int mobiliario = 0, recortes = 0;
					var sala = new HashSet<(int, int)>();
					var de = mapa.CentroDaCelula(porta.X, porta.Y - 1);
					publicas &= BlocoEm(zona, porta.X, porta.Y) == null && ObraNaCelula(zona, porta.X, porta.Y - 1) == null
						&& RegrasDeBloco.DoTerreno(mapa, de, porta.X, porta.Y - 1, false) == RecusaDeBloco.Predio
						&& Jandirus.Core.Tech.Assentamento.DoLugar(mapa, de, porta.X, porta.Y - 1, zona) == Jandirus.Core.Tech.RecusaDeAssento.LugarOcupado;
					for (int y = c.Y; y < c.Y + c.Altura; y++)
						for (int x = c.X; x < c.X + c.Largura; x++)
						{
							bool parte = c.Contem(x, y), piso = c.Interior(x, y), parede = parte && !piso;
							paredes &= mapa.BloqueadaNoArquivo(x, y) == parede && vista.BloqueadaNoArquivo(x, y) == parede
								&& !mapa.EhAgua(x, y) && !mapa.Indestrutivel(x, y) && mapa.CasaDoBairro(x, y) == parte;
							internos &= mapa.NasceuDentro(x, y) == piso && (Bairros.CasaEm(zona.Name, x, y)?.Porta == porta) == parte;
							if (piso) sala.Add((x, y));
							if (Bairros.Movel(c, x, y) != null) { mobiliario++; moveis &= piso && x != porta.X; }
							var tile = bairro.TileEm(x, y);
							if (!parte) { recortes++; faces &= tile == null; }
							else if (c.Contem(x, y + 1))
							{
								faces &= tile == estilo.Telhado;
								if (tile is { } t) telhados.Add(t);
							}
							else if (x == porta.X) faces &= tile == estilo.Porta;
							else
							{
								faces &= tile == estilo.Parede || tile == estilo.Janela;
								if (tile == estilo.Parede) fachadas.Add(estilo.Parede);
							}
						}
					// (2026-12-18, o pedido 445) Medidas tiradas do lote e da porta, independentes da formula de Contem.
					if (terra445)
					{
						total445++;
						formas &= recortes > 0;
						cupulas445.Add(c.Cupula445);
						desenhos445 &= c.Cupula445 is >= 1 and <= 28 && c.Cupula445 != anterior445;
						anterior445 = c.Cupula445;
						bool pequena = c.Largura == 5;
						int[] largura = pequena ? [3, 5, 5, 3, 1] : [3, 5, 7, 5, 3];
						int[] faixa = pequena ? [0, 3, 3, 1, 0] : [0, 3, 5, 3, 0];
						curvas445 &= c.Largura is 5 or 7 && c.Altura == 5 && c.X + c.Largura / 2 == porta.X;
						for (int j = 0; j < 5; j++)
							for (int dx = -3; dx <= 3; dx++)
							{
								int x = porta.X + dx, y = c.Y + j;
								curvas445 &= c.Contem(x, y) == (2 * Math.Abs(dx) < largura[j])
									&& sala.Contains((x, y)) == (2 * Math.Abs(dx) < faixa[j]);
							}
						int coluna = pequena ? 1 : 2, linha = c.Y + coluna;
						bool Quarto(int lado) =>
							Bairros.Movel(c, porta.X + lado * coluna, linha)?.Estado == "bed"
							&& Bairros.Movel(c, porta.X - lado * coluna, linha)?.Estado == "table1"
							&& Bairros.Movel(c, porta.X - lado, linha + 1)?.Estado == "stool"
							&& Bairros.Movel(c, porta.X + lado, linha + 1)?.Estado is "shelves" or "bookcase";
						quartos445 &= c.Cupula445 switch
						{
							1 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 => Quarto(-1),
							3 or 21 or 22 or 23 or 24 or 25 or 26 or 27 or 28 => Quarto(1),
							_ => Quarto(-1) || Quarto(1),
						};
					}
					else
					{
						desenhos445 &= c.Cupula445 == 0;
						formas &= (recortes == 0) == (c.Formato == CidadeProcedural.Planta.Retangular);
					}
					moveis &= mobiliario >= 2;
					internos &= sala.Count >= 7 && Enumerable.Range(1, 3).All(d => sala.Contains((porta.X, porta.Y - d)));
					var onda = new Queue<(int, int)>();
					onda.Enqueue(porta);
					while (onda.TryDequeue(out var q))
						foreach (var lado in new[] { (q.Item1 - 1, q.Item2), (q.Item1 + 1, q.Item2), (q.Item1, q.Item2 - 1), (q.Item1, q.Item2 + 1) })
							if (sala.Remove(lado)) onda.Enqueue(lado);
					internos &= sala.Count == 0;
				}
				formas &= plantasDaRua.Count == 7;
				// (2026-12-18, o pedido 445) Nenhum bairro da Terra fica com uma colecao parcial.
				if (terra445) desenhos445 &= cupulas445.Count == 28;
				estilos &= telhados.Count == 5 && fachadas.Count >= 4;
			}
			int nasRuas = 0;
			for (ulong k = 1; k <= 30; k++)
			{
				var (x, y) = Caminho.Celula(PontoDeHabitante(zona, k));
				if (bairros.Any(b => b.EhEstrada(x, y))) nasRuas++;
			}
			moradores &= nasRuas > 0;
			detalhe += $"moradores {nasRuas}. ";
		}
		checa("CID1. os bairros dos cinco mundos tem portas de ataque e Namek nao muda", desenho, detalhe);
		checa("CID2. a mesma casa barra a vista e o corpo", paredes, detalhe);
		checa("CID3. ruas ligadas, livres e com soleira para cada porta", ruas, detalhe);
		checa("CID4. cada planeta tem habitantes nas ruas", moradores, detalhe);
		checa("CID9. cada cidade cresceu nos dois eixos e tem o numero combinado de casas", tamanho, detalhe);
		checa("CID10. lotes, calcadas e avenidas nao se sobrepoem", separadas, detalhe);
		// (2026-12-18, o pedido 445) A cupula recorta inclusive os lotes antes retangulares.
		checa("CID11. sete formatos por bairro, com recortes em todos os lotes da Terra e nas demais plantas nao retangulares", formas, detalhe);
		checa("CID445.1. os 28 desenhos em cada bairro, sem repeticao seguida, so nas 205 casas da Terra", desenhos445 && total445 == 205, detalhe);
		checa("CID445.2. a parede e o piso seguem a curva nas duas larguras, com a porta no eixo", curvas445, detalhe);
		checa("CID445.3. quarto na torre, mesa do outro lado e assento e estante na curva", quartos445, detalhe);
		checa("CID12. cinco telhados e pelo menos quatro paredes em cada bairro", estilos, detalhe);
		checa("CID13. telhado, parede, janela e porta acompanham as alas", faces, detalhe);
		checa("CID14. todas as entradas no mesmo endereco com porta publica do mapa", portas, detalhe);
		checa("CID15. o piso inteiro tem teto e caminho desde a soleira", internos, detalhe);
		checa("CID16. mobilia na lateral e caminho central livre em todas as casas", moveis, detalhe);
		checa("CID25. soleiras livres de construcao particular", entradas, detalhe);
		checa("CID17. predios publicos sem dono, bloco ou obra particular", publicas, detalhe);

		var terra = ZoneKey.Premade("Earth");
		var casa = Bairros.De(terra.Name)[0].Casas[0];
		var m = MapaDaZonaOuCatalogo(terra)!;
		var olho = MapaDaVista(terra)!;
		var p = casa.Porta;
		var vilao = new ServerPlayer { Zone = terra, Pos = m.CentroDaCelula(p.X, p.Y + 5) };
		var chave = ChaveDeEstado(terra);
		bool havia = _cenarioCaido.ContainsKey(chave);
		var terreno = Bairros.De(terra.Name)[0].Celulas().Where(t => casa.Contem(t.X, t.Y) && !m.Aberta(t.X, t.Y)).ToList();
		try
		{
			checa("CID5. a casa nao cai de longe", !AtacarCidade(terra, p.X, p.Y, vilao), "");
			vilao.Pos = m.CentroDaCelula(p.X, p.Y + 1);
			// (2026-12-15, o pedido 393) Porta aberta tambem cai, inclusive o temporizador.
			AbrirPorta(chave, p.X, p.Y, NowMs());
			bool aberta = m.Aberta(p.X, p.Y) && olho.Aberta(p.X, p.Y);
			bool atingiu = AtacarCidade(terra, p.X, p.Y, vilao);
			checa("CID18. a casa aberta perde piso, vigas e porta sem atingir o recuo",
				aberta && !_portasAbertas[chave].ContainsKey(p) && !m.Aberta(casa.X, casa.Y) && !olho.Aberta(casa.X, casa.Y)
				&& !CelulaSobTeto(terra, p.X, p.Y - 1), $"porta {p}, aberta {aberta}");
			checa("CID6. a demolicao abre todas as celulas e sai da lista de alvos",
				atingiu && !AlvosDaCidade(terra).Contains(p) && terreno.All(t => m.Aberta(t.X, t.Y) && olho.Aberta(t.X, t.Y))
				&& !AtacarCidade(terra, p.X, p.Y, vilao) && !m.Aberta(p.X, p.Y + 1), $"porta {p}, {terreno.Count} celulas, atingiu {atingiu}");
		}
		finally
		{
			foreach (var t in terreno)
			{
				m.Fechar(t.X, t.Y);
				olho.Fechar(t.X, t.Y);
				_cenarioCaido.GetValueOrDefault(chave)?.Remove((t.X, t.Y));
			}
			// (2026-12-15, o pedido 393) Uma base de outra versao, com o piso exatamente na soleira.
			var baseAntiga = new BaseDaZona { Zona = terra };
			baseAntiga.Celulas[(casa.Soleira.X + 1, casa.Soleira.Y)] = new BlocoDePe();
			PreservarBaseNosBairros(baseAntiga);   // (2026-12-15, o pedido 393) Piso vizinho.
			checa("CID26. um piso ao lado da entrada nao apaga a casa", terreno.All(t => !m.Aberta(t.X, t.Y) && !olho.Aberta(t.X, t.Y)), "");
			baseAntiga.Celulas.Clear();
			baseAntiga.Celulas[casa.Soleira] = new BlocoDePe();
			PreservarBaseNosBairros(baseAntiga);

			checa("CID19. preservar a base nao grava o recuo como ruina", !m.Aberta(casa.X, casa.Y) && !olho.Aberta(casa.X, casa.Y), "");
			checa("CID7. base antiga fica com o lote livre sem levar outra casa",
				terreno.All(t => m.Aberta(t.X, t.Y) && olho.Aberta(t.X, t.Y)) && AlvosDaCidade(terra).Count() == 204,
				$"porta {p}, lote {terreno.Count}");
			foreach (var t in terreno)
			{
				m.Fechar(t.X, t.Y);
				olho.Fechar(t.X, t.Y);
				_cenarioCaido.GetValueOrDefault(chave)?.Remove((t.X, t.Y));
			}
			if (!havia) _cenarioCaido.Remove(chave);
		}
	}

	private void RodarBancadaDosViloes(ServerPlayer pl)
	{
		GD.Print("\n[viloes] ================ OS VILOES AVULSOS (playtest, 2026-10-10) ================");
		int ok = 0, falhou = 0;
		void Checa(string nome, bool cond, string detalhe = "")
		{
			if (cond) { ok++; GD.Print($"[viloes]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
			else { falhou++; GD.PrintErr($"[viloes]   FALHA {nome}   [{detalhe}]"); }
		}

		// (2026-12-15, o pedido 393) Medir em mapas reais antes de o palco da invasao colocar suas bases.
		ProvarBairros(Checa);
		int karmaDeAntes = pl.Karma;
		double zeniDeAntes = pl.Ficha.Zeni, bpDeAntes = pl.Ficha.BP;
		ZoneKey terra = pl.Zone;
		bool ligadoDeAntes = VilaoAvulso.Ligado;

		// OS OUTROS "JOGADORES": corpos forjados com o `Peer` do host emprestado (e o que faz deles jogador pro `EhJogador`) -- o
		// Visitante de Vegeta, (2026-10-23) o Defunto e o Explorador das familias 27, e (2026-12-07, o pedido 313) o Isolado da familia 10.
		// O `Peer` volta no fim, antes de o corpo sair.
		List<ServerPlayer> forjados = [];
		ServerPlayer Forjar(string nome, ZoneKey z, Vec2 onde, double bp, bool morto = false)
		{
			var f = new ServerPlayer
			{
				Id = _nextId++, Peer = pl.Peer, Name = nome, Race = "Human", Genero = "Male", Idade = 25,
				Zone = z, Pos = onde, LastInputMs = NowMs(), Conta = "bancada_vilao_" + nome.ToLowerInvariant(), Slot = 0,
				Ficha = new Jandirus.Core.Stats.Fighter { Name = nome, Race = "Human", BP = bp, Idade = 25, maxstamina = 100, stamina = 100 },
				Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			f.Ficha.Class = "Normal";
			PorNoMundo(f);
			f.Ficha.dead = morto;
			forjados.Add(f);
			return f;
		}

		// O HOST AINDA NAO ESTA NA LISTA DA ZONA: as bancadas de 1o login rodam dentro do `Entrar`, ANTES da
		// linha que poe o corpo no mundo (`ZoneList(...).Add(pl)`). Pra "planeta com gente" e pra o aviso do
		// planeta (`AnunciarNoPlaneta`) ele precisa estar la, como estara meio quadro depois. A primeira rodada
		// desta bancada reprovou o nascimento por isso: nao havia "gente" em volta de quem o vilao nascer.
		List<ServerPlayer> daZona = ZoneList(pl.Zone.Hash);
		bool entrouPelaBancada = !daZona.Contains(pl);
		if (entrouPelaBancada) daZona.Add(pl);

		// Quem esta de pe por causa desta bancada, pra nada ficar pra tras.
		List<ServerPlayer> ViloesDePe() =>
			[.. _viloes.Select(v => _players.GetValueOrDefault(v.Npc)).Where(n => n != null).Select(n => n!)];
		void VencerORelogio(ZoneKey z) => _proximoVilao[z.Hash] = NowMs() - 1;

		// (2026-10-23) TODO EVENTO DE PE ACABA (o prazo vence agora) e o tique os fecha: a medida seguinte parte do zero, longe do teto.
		void EncerrarOsEventos()
		{
			foreach (EventoDeVilao e in _viloes) e.Ate = NowMs() - 1;
			TickDosViloes();
		}

		try
		{
			_viloes.Clear();
			_proximoVilao.Clear();
			VilaoAvulso.Ligado = true;
			SorteioDoVilaoDeTeste = 0.5;

			// (2026-10-23) O HOST A 1 MILHAO na Terra, e o Visitante (secao 4) a 1.000 em Vegeta: a media do servidor (~500 mil) fica longe
			// da de cada planeta, e "o vilao segue o planeta" nao passa por coincidencia (com os dois iguais, as duas medias dariam o mesmo).
			pl.Ficha.BP = 1_000_000;

			// ---------------------------------------------------------------- 1. o molde e as regras
			GD.Print("[viloes] -- 1) o molde e os numeros --");
			MoldeDeNpc? molde = _moldes?.Get(VilaoAvulso.Molde);
			Checa("(montagem) o molde `vilao_avulso` existe no npcs.json, e e do tipo proprio (Vilao)", molde is { Tipo: TipoDeNpc.Vilao });
			if (molde == null) return;

			// (2026-10-23) A FAIXA DO SORTEIO DE BP (`SorteioDeNpc.SortearBp`): de 85% a 115% da media, com o piso do molde por baixo.
			double piso = molde.BpPiso;
			bool NaFaixa(double bp, double media) =>
				bp >= Math.Max(media * 0.85, piso) - 0.5 && bp <= Math.Max(media * 1.15, piso) + 0.5;
			Checa("...sem estagios: nao e chefe, e as sagas nao sabem que ele existe", !molde.EhChefe);
			Checa("o vilao NASCE, e o recorte do dono sobre o inimigo COMUM continua de pe (os dois sao tipos diferentes)",
				  Povoamento.PodeNascer(TipoDeNpc.Vilao) && !Povoamento.PodeNascer(TipoDeNpc.Inimigo));
			Checa("O INTERVALO E ALEATORIO, entre o minimo e o maximo",
				  VilaoAvulso.ProximoIntervaloS(0) == VilaoAvulso.IntervaloMinS && VilaoAvulso.ProximoIntervaloS(1) == VilaoAvulso.IntervaloMaxS
				  && VilaoAvulso.ProximoIntervaloS(0.5) > VilaoAvulso.IntervaloMinS && VilaoAvulso.ProximoIntervaloS(0.5) < VilaoAvulso.IntervaloMaxS);
			Checa("O TETO: cabe enquanto ha vaga no servidor E no planeta",
				  VilaoAvulso.Cabe(0, 0) && !VilaoAvulso.Cabe(VilaoAvulso.MaxSimultaneos, 0) && !VilaoAvulso.Cabe(0, VilaoAvulso.MaxPorPlaneta));

			// ---------------------------------------------------------------- 2. onde
			GD.Print("[viloes] -- 2) que chao recebe vilao --");
			Checa("(montagem) o host esta num planeta com povo", RecebeVilao(terra), terra.Name);
			Checa("o Mirante, o Outro Mundo e o dentro de uma mente NAO recebem",
				  !RecebeVilao(ZoneKey.Premade("Lookout")) && !RecebeVilao(ZoneKey.Premade(Alem.ZonaDoOutroMundo))
				  && !RecebeVilao(ZoneKey.Interior("Interdimension", (ulong)pl.Id)));

			// ---------------------------------------------------------------- 3. o relogio
			GD.Print("[viloes] -- 3) o relogio de cada planeta com gente --");
			long agora = NowMs();
			TickDosViloes();
			Checa("PRIMEIRA VEZ COM GENTE: o relogio COMECA, e ninguem e recebido por um vilao",
				  _viloes.Count == 0 && _proximoVilao.TryGetValue(terra.Hash, out long marcado)
				  && Math.Abs(marcado - agora - (long)(VilaoAvulso.ProximoIntervaloS(0.5) * 1000)) < 2000,
				  _proximoVilao.TryGetValue(terra.Hash, out long m2) ? $"em {(m2 - agora) / 1000.0:0} s" : "sem relogio");

			TickDosViloes();
			Checa("antes da hora, nada nasce", _viloes.Count == 0);

			// ---------------------------------------------------------------- 4. o nascimento
			GD.Print("[viloes] -- 4) o nascimento --");
			VencerORelogio(terra);
			List<string> falas = Ouvir(TickDosViloes);
			ServerPlayer? vilao = ViloesDePe().FirstOrDefault();
			Checa("**NA HORA, UM VILAO APARECE NO PLANETA**", _viloes.Count == 1 && vilao != null);
			if (vilao == null) return;
			ZoneCollision? mapa = MapaDaZonaOuCatalogo(terra);
			float dist = (vilao.Pos - pl.Pos).Length / ZoneCollision.TileSize;
			Checa("...do molde certo, HOSTIL (nao e pacifico: a IA dele caca jogador) e sem dono",
				  vilao.Papel is { Tipo: TipoDeNpc.Vilao, Pacifico: false } && vilao.Peer == null && vilao.Zone.Equals(terra));
			Checa("...EM TERRA FIRME: uma vaga do habitat, fora de parede e de agua",
				  mapa != null && !mapa.BloqueiaEm(vilao.Pos, ModoDeTravessia.APe) && !mapa.EhAguaEm(vilao.Pos), $"({vilao.Pos.X:0}, {vilao.Pos.Y:0})");
			// A FAIXA COM DOIS TILES DE FOLGA: a vaga e medida pelo centro da celula, e o `PontoLivrePerto` ainda
			// pode empurrar o corpo pro tile livre vizinho.
			Checa("...a distancia jogavel de alguem: nem em cima, nem do outro lado do mapa",
				  dist >= VilaoAvulso.DistanciaMinTiles - 2 && dist <= VilaoAvulso.DistanciaMaxTiles + 2, $"{dist:0.#} tiles do host");
			Checa("...com a FORCA do molde: nunca abaixo do piso (`bpPiso`)", vilao.Ficha.BP >= molde.BpPiso, $"BP {vilao.Ficha.BP:N0}, piso {molde.BpPiso:N0}");
			// (a Terra so tem o host: a media do planeta e a do servidor dao o mesmo aqui -- quem separa as duas e Vegeta, mais abaixo)
			Checa("...e com a forca de quem esta na Terra: o host, a 1 milhao, no sorteio de 85-115%", NaFaixa(vilao.Ficha.BP, 1_000_000), $"BP {vilao.Ficha.BP:N0}");
			Checa("**O PLANETA E AVISADO**: o nome dele, pra que lado esta, o karma e o prazo",
				  Disse(falas, "VILÃO APARECEU") && Disse(falas, vilao.Name) && Disse(falas, "passos a") && Disse(falas, "karma"), Ultimos(falas));

			VencerORelogio(terra);
			TickDosViloes();
			Checa("O TETO POR PLANETA: com um de pe, a hora vence e nao nasce o segundo", _viloes.Count == 1);

			// um SEGUNDO planeta com gente: um corpo forjado em Vegeta, com o `Peer` do host emprestado
			ZoneKey vegeta = ZoneKey.Premade("Vegeta");
			Forjar("Visitante", vegeta, PontoDeNascimento(vegeta), 1_000);
			TickDosViloes();        // o relogio de Vegeta comeca
			VencerORelogio(vegeta);
			TickDosViloes();
			Checa("CADA PLANETA TEM O SEU RELOGIO: com gente em Vegeta, nasce um la tambem (dois no servidor)",
				  ViloesDeTeste(vegeta) == (2, 1), $"{ViloesDeTeste(vegeta)}");
			// (2026-10-23) A FORCA E A DO PLANETA: o Visitante esta sozinho em Vegeta, a 1.000, e o host na Terra a 1 milhao
			ServerPlayer? deVegetaNaChegada = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(vegeta));
			Checa("**27a. O VILAO DE VEGETA TEM A FORCA DE QUEM ESTA EM VEGETA** (dono, 2026-10-23: *\"escalar com o poder do planeta atual e "
				  + "nao do server\"*): a media do planeta -- o Visitante, 1.000 --, no sorteio de 85-115%, e nao a do servidor",
				  deVegetaNaChegada != null && NaFaixa(deVegetaNaChegada.Ficha.BP, 1_000),
				  $"BP {deVegetaNaChegada?.Ficha.BP:N0}; a do servidor daria {MediaDoServidor():N0}");

			// (2026-12-15, o pedido 392) A mesma semente de cada ficha sorteia o nome da raca que ela recebeu.
			var morador392 = _moldes?.Get("cidadao");
			bool nomes392 = molde.Nomes.Length == 0 && molde.NomesPorRaca.Count == 17 &&
				molde.NomesPorRaca.Values.All(lista => lista.Distinct().Count() >= 12 && !lista.Contains("Garra"));
			bool povo392 = morador392 != null && morador392.NomesPorRaca.Count == 17
				&& morador392.NomesPorRaca.Values.All(lista => lista.Distinct().Count() >= 18)
				&& _moldes?.Get("habitante_yardrat")?.Nomes.Distinct().Count() >= 25
				&& _moldes?.Get("soldado_do_freeza")?.Nomes.Distinct().Count() >= 40;
			Checa("392a. (pedido 392) 17 listas distintas de nomes de viloes, sem os apelidos antigos", nomes392);
			Checa("392b. (pedido 392) as listas de habitantes, o povo Yardrat e a tropa cresceram", povo392);
			string[] todos392 = [.. molde.NomesPorRaca.Values.SelectMany(nomes => nomes)];
			bool sorteou392 = todos392.Distinct().Count() == todos392.Length;
			foreach (string planeta392 in new[] { "Earth", "Vegeta", "Namek", "Icer", "Arlia", "Makyo_Star", "Gerado" })
			{
				var distintos392 = new HashSet<string>();
				for (ulong s392 = 1; s392 <= 20; s392++)
				{
					var ficha392 = SorteioDeNpc.Sortear(molde, s392, _racas!, _skills, planeta392, 1_000);
					distintos392.Add(ficha392.Nome);
					sorteou392 &= molde.NomesPorRaca.TryGetValue(ficha392.Raca, out var nomesDaRaca392) && nomesDaRaca392.Contains(ficha392.Nome);
				}
				sorteou392 &= distintos392.Count >= 4;
			}
			Checa("392c. (pedido 392) o sorteio de producao muda o nome sem sair da raca, inclusive no mundo gerado", sorteou392);

			// (2026-12-15, o pedido 391) O avulso deste evento de verdade na Terra. Sem moradores, ainda ha casas e o host nao e alvo.
			{
				_cercosDosViloes.TryGetValue(vilao, out var cidade391);
				Vec2 onde391 = vilao.Pos;
				try
				{
					if (cidade391 != null) cidade391.Povo.Moradores = [];
					vilao.Pos = pl.Pos;
					var alvo391 = PresaDoNpc(vilao);
					Checa("391a. (pedido 391) com casas de pe, o vilao ignora quem estiver ao lado e escolhe uma casa",
						alvo391 == null && cidade391?.Edificio is { } porta391 && AlvosDaCidade(terra).Contains(porta391) && !cidade391.Povo.Caiu);
					if (cidade391?.Edificio is { } e391)
					{
						vilao.Pos = CentroDoCerco(e391) + new Vec2(0, 5 * ZoneCollision.TileSize);
						Vec2 antes391 = vilao.Pos;
						Vec2 ate391 = CaminharNoCerco(vilao, cidade391);
						Checa("391b. (pedido 391) de longe ele caminha, nao derruba a casa de onde esta",
							(ate391 - antes391).Length > 0 && AlvosDaCidade(terra).Contains(e391) && cidade391.BaterEm == 0);
					}
				}
				finally { vilao.Pos = onde391; }
			}

			// (2026-12-15, o pedido 391) Arconia nao tem casas. Ninguem interfere entre o morador, o agressor e o curioso.
			void Cercar391()
			{
				ZoneKey z = ZoneKey.Premade("Arconia");
				int t = ZoneCollision.TileSize;
				Vec2 c = new(40.5f * t, 40.5f * t);
				ServerPlayer curioso = Forjar("Curioso391", z, c + new Vec2(0.5f * t, 0), 10_000);
				ServerPlayer agressor = Forjar("Agressor391", z, c + new Vec2(3 * t, 0), 10_000);
				ServerPlayer? habitante = NascerNpc("cidadao", z, c + new Vec2(8 * t, 0), 39101, planeta: "Earth");
				ServerPlayer? invasor = NascerNpc(VilaoAvulso.Molde, z, c, 39102, 10_000, planeta: "Earth");
				_bases.Remove(z.Hash, out var baseAntes);
				try
				{
					if (habitante == null || invasor == null || Bloco(ClasseDeBloco.Parede) is not { } def)
					{
						Checa("391pre. (pedido 391) o cenario de Arconia esta completo", false);
						return;
					}
					IniciarCerco(invasor);
					var cerco = _cercosDosViloes.GetValue(invasor, _ => throw new InvalidOperationException("cerco ausente"));
					invasor.Facing = Facing.East;
					invasor.PresaEngajada = curioso.Id;
					Mirar(invasor, curioso.Id);
					ServerPlayer? primeira = PresaDoNpc(invasor);
					Checa("391c. (pedido 391) morador antes do curioso, ate se o curioso estava na mira",
						primeira == habitante && invasor.PresaEngajada == habitante.Id && invasor.AlvoId != curioso.Id);
					Mirar(invasor, 0);
					Checa("391d. (pedido 391) o curioso no cone tambem nao leva o soco", AlvoNaFrente(invasor) != curioso);
					var ki = new Jandirus.Core.Combat.Projetil { Dono = invasor.Id };
					Checa("391e. (pedido 391) o ki do invasor nao engaja o curioso",
						!Acertar(ki, curioso) && curioso.UltimoAgressor == 0 && !AtacouHaPouco(invasor, curioso));
					habitante.UltimoAgressor = curioso.Id;
					habitante.RancorAte = NowMs() + 60_000;
					habitante.AgressorEmBerserk = curioso.Id;
					MarcarAgressao(habitante, invasor);
					Checa("391f. (pedido 391) o habitante atingido nao culpa o jogador proximo",
						habitante.UltimoAgressor == invasor.Id && habitante.RancorAte == 0
						&& habitante.AgressorEmBerserk == 0 && PresaDoNpc(habitante) == null);
					habitante.Combate.Nocautear(2);
					Checa("391g. (pedido 391) o morador caido ainda e alvo do cerco", PresaDoNpc(invasor) == habitante && invasor.Combate.Letal);
					habitante.Combate.Levantar();
					MarcarAgressao(invasor, agressor);
					Checa("391h. (pedido 391) o avulso so revida quem o atacou e retoma o golpe comum",
						PresaDoNpc(invasor) == agressor && !invasor.Combate.Letal && PouparNoCerco(invasor, curioso) && !PouparNoCerco(invasor, agressor));
					ki.Letal = true;
					Checa("391p. (pedido 391) o mesmo ki letal para o morador respeita o golpe comum contra quem revidou",
						!KiLetalNoCerco(ki, invasor, agressor) && KiLetalNoCerco(ki, invasor, habitante) && ki.Letal);
					agressor.Ficha.dead = true;
					Checa("391i. (pedido 391) saiu o agressor e a atencao voltou ao morador", PresaDoNpc(invasor) == habitante);
					_ultimoAtaque.Remove((agressor.Id, invasor.Id));
					invasor.RancorAte = 0;
					_ultimoAtaque.Remove((invasor.Id, habitante.Id));
					PresaDoNpc(invasor);
					cerco.ReconsiderarEm = 0;
					PresaDoNpc(invasor);
					Checa("391j. (pedido 391) o desvio de um morador inacessivel nao antecipa a fase de jogadores",
						PresaDoNpc(invasor) == null && !cerco.Povo.Caiu && cerco.DesviarAte.ContainsKey((habitante.Id, 0, 0)));

					var parede = new BlocoDePe
					{
						Tipo = def.Id, Def = def, ZonaTipo = z.Kind, ZonaNome = z.Name, ZonaSeed = z.Seed,
						X = 42, Y = 40, DonoConta = "bancada_cerco", DonoNome = "Arconia",
					};
					GuardarBloco(parede);
					Checa("391q. (pedido 391) o impacto antes da queda do povo nao registra a parede como derrubada",
						!DerrubarBlocoSeAguenta(parede, parede.Resistencia, invasor) && BlocoEm(z, 42, 40) == parede);
					habitante.Ficha.dead = true;
					curioso.Pos = c + new Vec2(9 * t, 0);
					Checa("391k. (pedido 391) com a cidade e o povo vencidos, a base e alvo antes de quem esta longe",
						PresaDoNpc(invasor) == null && cerco.Edificio == (42, 40) && cerco.Povo.Caiu);
					curioso.Pos = c + new Vec2(t, 0);
					Checa("391l. (pedido 391) agora o curioso e alvo mesmo sem ter atacado", PresaDoNpc(invasor) == curioso && !PouparNoCerco(invasor, curioso));
				}
				finally
				{
					if (_bases.TryGetValue(z.Hash, out var temporaria))
						foreach (var b in temporaria.Celulas.Values.ToList()) EsquecerBloco(temporaria, b);
					_bases.Remove(z.Hash);
					if (baseAntes != null) _bases[z.Hash] = baseAntes;
					if (invasor != null)
					{
						_ultimoAtaque.Remove((agressor.Id, invasor.Id));
						if (habitante != null) _ultimoAtaque.Remove((invasor.Id, habitante.Id));
						RemoverNpc(invasor);
					}
					if (habitante != null) RemoverNpc(habitante);
					foreach (ServerPlayer f in new[] { curioso, agressor })
					{
						f.Peer = null;
						forjados.Remove(f);
						RemoverNpc(f);
					}
				}
			}
			Cercar391();

			// ---------------------------------------------------------------- 5. derrotar
			GD.Print("[viloes] -- 5) derrotar ou matar da karma, uma vez, a quem derrotou --");
			pl.Karma = 0;
			// (2026-10-13) O VILAO CARREGA ZENI, e quem o derrota fica com ele -- ver `BolsaDeNpc` e `VilaoFoiDerrotado`.
			double bolsaDoVilao = vilao.Ficha.Zeni, meuZeni = pl.Ficha.Zeni;
			Checa($"(montagem) o vilao nasce com a bolsa dele: entre {BolsaDeNpc.ZeniMinDoVilao:N0} e {BolsaDeNpc.ZeniMaxDoVilao:N0} zeni",
				  bolsaDoVilao >= BolsaDeNpc.ZeniMinDoVilao && bolsaDoVilao <= BolsaDeNpc.ZeniMaxDoVilao, $"{bolsaDoVilao:N0}");
			double repAntes = ReputacaoDe(terra.Name, pl.Conta);
			Nocautear(vilao);   // (2026-12-09, o pedido 344) o nocaute de verdade (`GameServer.Admin.cs`): o derrotado agora fica no chao enquanto ele dura
			falas = Ouvir(() => AoPerderALuta(vilao, pl, morreu: false));
			Checa($"**NOCAUTEAR O VILAO DA KARMA** (+{VilaoAvulso.KarmaPorDerrotar}) a quem nocauteou", pl.Karma == VilaoAvulso.KarmaPorDerrotar, $"karma {pl.Karma}");
			double repDepois = ReputacaoDe(terra.Name, pl.Conta);
			Checa($"**...E REPUTACAO COM O PLANETA** (+{VilaoAvulso.ReputacaoPorDerrotar:0}, dono 2026-10-25): a Terra, onde o vilao apareceu, "
				  + "fica devendo a quem o derrotou", Math.Abs(repDepois - repAntes - VilaoAvulso.ReputacaoPorDerrotar) < 1e-6,
				  $"reputacao na Terra {repAntes:0} -> {repDepois:0}");
			Checa("**...E O ZENI QUE ELE CARREGAVA**: a bolsa do vilao vai inteira pra carteira de quem o derrotou, e o jogador le quanto",
				  Math.Abs(pl.Ficha.Zeni - meuZeni - bolsaDoVilao) < 1e-6 && vilao.Ficha.Zeni < 1 && Disse(falas, "zeni"), $"{meuZeni:N0} -> {pl.Ficha.Zeni:N0} (bolsa {bolsaDoVilao:N0}); {Ultimos(falas)}");
			Checa("...e o planeta fica sabendo quem foi", Disse(falas, "derrotou o vilão"), Ultimos(falas));
			AoPerderALuta(vilao, pl, morreu: true);
			Checa("...UMA VEZ: matar o mesmo vilao que ja estava no chao nao paga de novo (nem o karma, nem o zeni, nem a reputacao)",
				  pl.Karma == VilaoAvulso.KarmaPorDerrotar && Math.Abs(pl.Ficha.Zeni - meuZeni - bolsaDoVilao) < 1e-6
				  && Math.Abs(ReputacaoDe(terra.Name, pl.Conta) - repDepois) < 1e-6,
				  $"karma {pl.Karma}, zeni {pl.Ficha.Zeni:N0}, reputacao {ReputacaoDe(terra.Name, pl.Conta):0}");

			// (2026-12-09, o pedido 344) O DERROTADO NOCAUTEADO FICA NO CHAO enquanto o nocaute dura -- o dono: *"permita q viloes desmaiem e
			// nao sumam na hora assim quem nocauteou ganha o karma e reputacao"*. Quando se levanta, vai embora calado.
			long antesDoFim = NowMs();
			TickDosViloes();
			Checa("(o pedido 344) **O VILAO NOCAUTEADO DESMAIA E FICA NO CHAO**: derrotado e pago, ele continua no mundo, caido e vivo, enquanto o "
				  + "nocaute dura -- e o evento continua aberto",
				  _players.ContainsKey(vilao.Id) && vilao.Ficha.KO && !vilao.Ficha.dead && ViloesDeTeste(terra).NoPlaneta == 1,
				  $"no mundo {_players.ContainsKey(vilao.Id)}; KO {vilao.Ficha.KO}; morto {vilao.Ficha.dead}; no planeta {ViloesDeTeste(terra).NoPlaneta}");
			vilao.Combate?.Levantar();
			antesDoFim = NowMs();
			List<string> fimDoVilao = Ouvir(() => TickDosViloes());
			Checa("...e quando ele SE LEVANTA vai embora no tique seguinte (o corpo sai do mundo) e o evento fecha, calado (o mundo ja ouviu quem "
				  + "o derrotou)",
				  !_players.ContainsKey(vilao.Id) && ViloesDeTeste(terra).NoPlaneta == 0 && !Disse(fimDoVilao, "foi embora"), Ultimos(fimDoVilao));
			Checa("...e o intervalo do planeta conta DO FIM do evento",
				  _proximoVilao[terra.Hash] >= antesDoFim + (long)(VilaoAvulso.IntervaloMinS * 1000) - 50);

			VencerORelogio(terra);
			TickDosViloes();
			ServerPlayer? segundo = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(terra));
			Checa("(montagem) outro vilao nasce na Terra", segundo != null);
			if (segundo == null) return;
			pl.Karma = 0;
			double bolsaDoSegundo = segundo.Ficha.Zeni, zeniAntesDoSegundo = pl.Ficha.Zeni;
			double repAntesDoSegundo = ReputacaoDe(terra.Name, pl.Conta);
			segundo.Combate.Morrer(ignorarSeguro: true);
			falas = Ouvir(() => AoPerderALuta(segundo, pl, morreu: true));
			Checa($"**MATAR O VILAO TAMBEM DA KARMA** (+{VilaoAvulso.KarmaPorDerrotar})", pl.Karma == VilaoAvulso.KarmaPorDerrotar && Disse(falas, "acabou com o vilão"), Ultimos(falas));
			Checa($"...e a reputacao com o planeta (+{VilaoAvulso.ReputacaoPorDerrotar:0}) tambem vem pra quem MATA",
				  Math.Abs(ReputacaoDe(terra.Name, pl.Conta) - repAntesDoSegundo - VilaoAvulso.ReputacaoPorDerrotar) < 1e-6,
				  $"{repAntesDoSegundo:0} -> {ReputacaoDe(terra.Name, pl.Conta):0}");
			Checa("**MATAR O VILAO DA ZENI** (dono, 2026-10-13): quem mata fica com a bolsa dele",
				  bolsaDoSegundo >= 1 && Math.Abs(pl.Ficha.Zeni - zeniAntesDoSegundo - bolsaDoSegundo) < 1e-6, $"{zeniAntesDoSegundo:N0} -> {pl.Ficha.Zeni:N0} (bolsa {bolsaDoSegundo:N0})");
			TickDosViloes();
			Checa("...e o evento fecha (o corpo morto sai pelo caminho de todo NPC)", ViloesDeTeste(terra).NoPlaneta == 0);

			// quem derruba NAO e jogador: ninguem ganha karma
			ServerPlayer? deVegeta = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(vegeta));
			Checa("(montagem) o vilao de Vegeta continua de pe", deVegeta != null);
			if (deVegeta == null) return;
			pl.Karma = 0;
			ServerPlayer? outroNpc = NascerNpc("cidadao", vegeta, deVegeta.Pos, 0x7120_0001UL);
			if (outroNpc != null)
			{
				double zeniAntesDoNpc = pl.Ficha.Zeni;
				falas = Ouvir(() => AoPerderALuta(deVegeta, outroNpc, morreu: false));
				Checa("derrubado por um NPC, o vilao cai e NINGUEM ganha karma (nem zeni)", pl.Karma == 0 && Math.Abs(pl.Ficha.Zeni - zeniAntesDoNpc) < 1e-6 && Disse(falas, "caiu"), Ultimos(falas));
				TickDosViloes();
				RemoverNpc(outroNpc);
			}

			// CONTRA-EXEMPLO DA REPUTACAO (o jogo de antes): o mesmo nocaute, num vilao novo da Terra, nao muda a reputacao.
			VencerORelogio(terra);
			TickDosViloes();
			ServerPlayer? terceiro = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(terra));
			Checa("(montagem) um terceiro vilao nasce na Terra", terceiro != null);
			if (terceiro != null)
			{
				double repAntesDoTerceiro = ReputacaoDe(terra.Name, pl.Conta);
				VilaoNaoDaReputacaoDeTeste = true;
				try { Ouvir(() => AoPerderALuta(terceiro, pl, morreu: false)); }
				finally { VilaoNaoDaReputacaoDeTeste = false; }
				Checa("(defeito injetado: o vilao nao da reputacao, o jogo de antes) o nocaute nao mexe na reputacao com a Terra -- a regua de "
					  + "cima REPROVA", Math.Abs(ReputacaoDe(terra.Name, pl.Conta) - repAntesDoTerceiro) < 1e-6,
					  $"{repAntesDoTerceiro:0} -> {ReputacaoDe(terra.Name, pl.Conta):0}");
				TickDosViloes();
			}

			// ---------------------------------------------------------------- 6. o prazo
			GD.Print("[viloes] -- 6) o prazo --");
			VencerORelogio(terra);
			TickDosViloes();
			ServerPlayer? demorado = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(terra));
			Checa("(montagem) um vilao de pe na Terra", demorado != null);
			if (demorado == null) return;
			pl.Karma = 0;
			foreach (EventoDeVilao e in _viloes) e.Ate = NowMs() - 1;
			falas = Ouvir(TickDosViloes);
			Checa("**NINGUEM O DERROTOU E O PRAZO VENCEU: ELE VAI EMBORA**, o planeta e avisado e ninguem ganha karma",
				  !_players.ContainsKey(demorado.Id) && ViloesDeTeste(terra).NoPlaneta == 0 && pl.Karma == 0 && Disse(falas, "foi embora"), Ultimos(falas));

			// ---------------------------------------------------------------- a chave e o defeito
			VilaoAvulso.Ligado = false;
			VencerORelogio(terra);
			TickDosViloes();
			Checa("com a chave geral DESLIGADA (`VilaoAvulso.Ligado`) a hora vence e nada nasce", ViloesDeTeste(terra).NoPlaneta == 0);
			VilaoAvulso.Ligado = true;

			VencerORelogio(terra);
			TickDosViloes();
			ServerPlayer? repetido = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(terra));
			if (repetido != null)
			{
				// (defeito injetado: o vilao nao paga zeni) -- a v0.2.0, em que o premio era so o karma. NUM VILAO NOVO, e
				// antes do defeito de baixo: aquele derruba o mesmo corpo duas vezes, e a bolsa so paga uma.
				double antesDoDefeito = pl.Ficha.Zeni;
				VilaoNaoPagaZeniDeTeste = true;
				try
				{
					AoPerderALuta(repetido, pl, morreu: false);
					Checa("(defeito injetado: derrotar o vilao nao rende zeni) a carteira de quem o derrotou nao muda, e a bolsa fica com ele -- a regua sabe reprovar",
						  Math.Abs(pl.Ficha.Zeni - antesDoDefeito) < 1e-6 && repetido.Ficha.Zeni >= 1, $"{antesDoDefeito:N0} -> {pl.Ficha.Zeni:N0}");
				}
				finally { VilaoNaoPagaZeniDeTeste = false; }

				pl.Karma = 0;
				VilaoPagaDeNovoDeTeste = true;
				try
				{
					Ouvir(() => { AoPerderALuta(repetido, pl, morreu: false); AoPerderALuta(repetido, pl, morreu: true); });
					Checa("(defeito injetado: o premio e pago a cada queda) nocautear e depois matar o MESMO vilao paga duas vezes -- a regua sabe reprovar",
						  pl.Karma == VilaoAvulso.KarmaPorDerrotar * 2, $"karma {pl.Karma}");
				}
				finally { VilaoPagaDeNovoDeTeste = false; }
			}

			// ---------------------------------------------------------------- 7. so os vivos do planeta (2026-10-23)
			GD.Print("[viloes] -- 7) a forca e a dos VIVOS do planeta, e nao a do servidor (dono, 2026-10-23) --");
			EncerrarOsEventos();
			// UM MORTO DE 50 MILHOES CAIDO EM VEGETA (o corpo de quem acabou de cair, ou o visitante com o passe do Enma): o dono disse
			// "os jogadores VIVOS". Ele entra na media do SERVIDOR (que conta os mortos) e nao pode entrar na do planeta.
			Forjar("Defunto", vegeta, PontoDeNascimento(vegeta) + new Vec2(2 * ZoneCollision.TileSize, 0), 50_000_000, morto: true);
			VencerORelogio(vegeta);
			TickDosViloes();
			ServerPlayer? comOMorto = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(vegeta));
			Checa("**27b. ...SO OS VIVOS CONTAM**: um morto de 50 milhoes caido em Vegeta nao muda a media do planeta -- o vilao continua na faixa do Visitante",
				  comOMorto != null && NaFaixa(comOMorto.Ficha.BP, 1_000), $"BP {comOMorto?.Ficha.BP:N0}; a do servidor daria {MediaDoServidor():N0}");

			// O CONTRA-EXEMPLO: a media do servidor inteiro (o host da Terra e o morto contam), o jogo de antes
			EncerrarOsEventos();
			VilaoPelaMediaDoServidorDeTeste = true;
			try { VencerORelogio(vegeta); TickDosViloes(); }
			finally { VilaoPelaMediaDoServidorDeTeste = false; }
			ServerPlayer? peloServidor = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(vegeta));
			double doServidor = MediaDoServidor();
			Checa("(defeito injetado: a media do servidor inteiro, o jogo de antes) o vilao de Vegeta nasce na faixa do SERVIDOR, longe da do Visitante -- as reguas 27a e 27b REPROVAM",
				  peloServidor != null && NaFaixa(peloServidor.Ficha.BP, doServidor) && !NaFaixa(peloServidor.Ficha.BP, 1_000),
				  $"BP {peloServidor?.Ficha.BP:N0}; media do servidor {doServidor:N0}");
			EncerrarOsEventos();

			// ---------------------------------------------------------------- 9. (2026-10-31, o pedido 196) a Chave da Sala do Tempo
			// O dono: *"faça com q viloes na terra tenham uma chance (bem baixa) de dropar uma "htc key" (...) Elas vao direto pro inventario da
			// pessoa ao dropar de vilao"*. Pelo funil de producao da derrota, com o sorteio da chave na mao da bancada.
			GD.Print("[viloes] -- 9) o vilao da TERRA deixa, as vezes, a Chave da Sala do Tempo (o pedido 196) --");
			string chave = Jandirus.Core.Items.CatalogoDeItens.ChaveDaSala;
			int ChavesDoHost() => pl.Mochila.Quantos(chave);
			ServerPlayer? NovoEm(ZoneKey onde)
			{
				EncerrarOsEventos();
				VencerORelogio(onde);
				TickDosViloes();
				return ViloesDePe().FirstOrDefault(v => v.Zone.Equals(onde));
			}
			pl.Mochila.Tirar(chave, 99);
			Checa("(o pedido 196) 9. a chance da chave e BEM BAIXA: 3% por vilao derrotado", Math.Abs(ChanceDaChaveNoVilao - 0.03) < 1e-12, $"{ChanceDaChaveNoVilao}");

			ServerPlayer? comSorte = NovoEm(terra);
			SorteioDaChaveDeTeste = ChanceDaChaveNoVilao / 2;   // o sorteio que CAI
			falas = comSorte == null ? [] : Ouvir(() => AoPerderALuta(comSorte, pl, morreu: false));
			Checa("(o pedido 196) 9a. **O VILAO DA TERRA DEIXA A CHAVE NO SORTEIO QUE CAI**: ela vai direto pra mochila de quem o derrotou, e o jogador le",
				  comSorte != null && ChavesDoHost() == 1 && Disse(falas, "deixou cair uma Chave da Sala do Tempo"), $"{ChavesDoHost()} chave(s); {Ultimos(falas)}");

			ServerPlayer? semSorte = NovoEm(terra);
			SorteioDaChaveDeTeste = ChanceDaChaveNoVilao * 1.5;   // o sorteio que NAO cai
			if (semSorte != null) Ouvir(() => AoPerderALuta(semSorte, pl, morreu: false));
			Checa("(o pedido 196) 9b. ...e no sorteio que NAO cai (acima dos 3%), nada", semSorte != null && ChavesDoHost() == 1, $"{ChavesDoHost()} chave(s)");

			ServerPlayer? deVegetaComSorte = NovoEm(vegeta);
			SorteioDaChaveDeTeste = 0;
			if (deVegetaComSorte != null) Ouvir(() => AoPerderALuta(deVegetaComSorte, pl, morreu: false));
			Checa("(o pedido 196) 9c. **SO O VILAO DA TERRA**: o de Vegeta, no sorteio que cairia, nao deixa a chave",
				  deVegetaComSorte != null && ChavesDoHost() == 1, $"{ChavesDoHost()} chave(s)");

			ServerPlayer? emTodoPlaneta = NovoEm(vegeta);
			ChaveEmTodoPlanetaDeTeste = true;
			try { if (emTodoPlaneta != null) Ouvir(() => AoPerderALuta(emTodoPlaneta, pl, morreu: false)); }
			finally { ChaveEmTodoPlanetaDeTeste = false; }
			Checa("   DEFEITO INJETADO (a chave do vilao de qualquer planeta): o de Vegeta tambem a deixa -- a regua 9c reprovaria",
				  emTodoPlaneta != null && ChavesDoHost() == 2, $"{ChavesDoHost()} chave(s)");

			// a MOCHILA CHEIA: a chave cai aos pes, e nao some
			List<Jandirus.Core.Items.Pilha> pilhasGuardadas = [.. pl.Mochila.Pilhas];
			pl.Mochila.Pilhas.RemoveAll(p => p.Id == chave);
			while (!pl.Mochila.Cheio) pl.Mochila.Pilhas.Add(new Jandirus.Core.Items.Pilha(Jandirus.Core.Items.CatalogoDeItens.Scouter, 1));
			int noChaoAntes = LargadosDe(terra.Hash).Count(l => l.Item == chave);
			ServerPlayer? mochilaCheia = NovoEm(terra);
			SorteioDaChaveDeTeste = 0;
			falas = mochilaCheia == null ? [] : Ouvir(() => AoPerderALuta(mochilaCheia, pl, morreu: false));
			int noChaoDepois = LargadosDe(terra.Hash).Count(l => l.Item == chave);
			pl.Mochila.Pilhas = pilhasGuardadas;
			Checa("(o pedido 196) 9d. **COM A MOCHILA CHEIA, A CHAVE CAI AOS PES** -- e nao some -- e o jogador le",
				  mochilaCheia != null && noChaoDepois == noChaoAntes + 1 && Disse(falas, "caiu aos seus pés"), $"no chao {noChaoAntes} -> {noChaoDepois}; {Ultimos(falas)}");
			foreach (Jandirus.Core.Items.Largado l in LargadosDe(terra.Hash).Where(l => l.Item == chave).ToList()) LargadosDe(terra.Hash).Remove(l);
			pl.Mochila.Tirar(chave, 99);
			SorteioDaChaveDeTeste = null;
			EncerrarOsEventos();

			// ---------------------------------------------------------------- 11. o vilao que desmaia (2026-12-09, o pedido 344)
			// O dono: *"permita q viloes desmaiem e nao sumam na hora assim quem nocauteou ganha o karma e reputacao e permite q bios e majins
			// absorvam sem perder karma"*. O vilao derrotado fica no chao; o bio e o Majin que o absorvem ali nao perdem karma nem reputacao --
			// e o premio ja foi de quem o derrubou. O contra: o cidadao caido, que custa a quem o bebe (a regua mede de verdade).
			GD.Print("[viloes] -- 11) o vilao derrotado fica no chao, e absorve-lo nao custa karma nem reputacao (o pedido 344) --");
			long relogio344 = AdiantoDoRelogioDeTeste;
			ServerPlayer? cidadao344 = null;
			List<ServerPlayer> absorvedores344 = [];
			SorteioDaChaveDeTeste = 0.5;
			try
			{
				ServerPlayer? VilaoNovo344()
				{
					EncerrarOsEventos();
					VencerORelogio(terra);
					TickDosViloes();
					ServerPlayer? novo344 = ViloesDePe().FirstOrDefault(n344 => n344.Zone.Equals(terra) && !n344.Ficha.KO);
					if (novo344 != null) novo344.Cerebro = null;   // parado: quem mexe nele e a familia
					return novo344;
				}
				double RepTotal344(ServerPlayer q344) => ReputacaoDe(q344.Conta).Values.Sum();
				ServerPlayer Absorvedor344(string nome344, string raca344)
				{
					ServerPlayer a344 = Forjar(nome344, terra, pl.Pos, 1_000_000);
					a344.Race = a344.Ficha.Race = raca344;
					a344.Slot = -1;   // fora do disco e do crime da Patrulha; o karma (o `Peer` emprestado) e a reputacao (a conta) valem igual
					absorvedores344.Add(a344);
					return a344;
				}
				void AoLado344(ServerPlayer quem344, ServerPlayer caido344)
				{
					quem344.Pos = caido344.Pos + new Vec2(ZoneCollision.TileSize * 0.9f, 0);
					quem344.Altitude = caido344.Altitude;
					quem344.AlvoId = caido344.Id;
					caido344.UltimoAgressor = quem344.Id;
					caido344.RancorAte = NowMs() + 60_000;
				}
				ServerPlayer bio344 = Absorvedor344("BioDoChao", Jandirus.Core.Races.BioAndroids.Raca);
				bio344.Ficha.bio_lab_born = true;
				bio344.Ficha.bio_stage = Jandirus.Core.Races.BioAndroids.Imperfeito;
				ServerPlayer majin344 = Absorvedor344("MajinDoChao", "Majin");
				majin344.Livro.Dar(Jandirus.Core.Combat.AbsorcaoMajin.Skill);

				// 11a. o BIO bebe o vilao derrotado e caido: o tique dos viloes passa no meio, e ele seca e some -- sem custo nenhum
				ServerPlayer? v344a = VilaoNovo344();
				bool abriu344 = false;
				int karmaBio344 = bio344.Karma;
				double repBio344 = RepTotal344(bio344);
				if (v344a != null)
				{
					Nocautear(v344a);
					AoPerderALuta(v344a, pl, morreu: false);
					TickDosViloes();
					AoLado344(bio344, v344a);
					_prontoAbsorver.Remove(bio344.Id);
					UsarHabilidade(bio344, "absorver");
					abriu344 = _execucoesDoBio.ContainsKey(bio344.Id);
					TickDosViloes();
					AdiantoDoRelogioDeTeste += (long)(Jandirus.Core.Races.BioAndroids.SegundosDaExecucao * 1000) + 50;
					TickDasExecucoesDoBio();
					TirarOsNpcsMortos();
				}
				Checa("(o pedido 344) 11a. **O BIO BEBE O VILAO CAIDO SEM PERDER KARMA NEM REPUTACAO**: derrotado, ele fica no chao (o tique dos "
					  + "viloes passa e ele continua la); a execucao se consuma, e o karma e a reputacao do bio ficam onde estavam",
					  v344a != null && abriu344 && v344a.Ficha.dead && v344a.SumiuAbsorvido && bio344.Karma == karmaBio344
					  && RepTotal344(bio344) == repBio344,
					  $"nasceu {v344a != null}; abriu {abriu344}; morto {v344a?.Ficha.dead}; sumiu {v344a?.SumiuAbsorvido}; karma {karmaBio344} -> "
					  + $"{bio344.Karma}; reputacao {repBio344:0} -> {RepTotal344(bio344):0}");

				// 11b. CONTRA-EXEMPLO: o CIDADAO caido, bebido pelo mesmo bio -- esse custa karma e reputacao
				int karmaCidadao344 = bio344.Karma;
				double repCidadao344 = RepTotal344(bio344);
				cidadao344 = NascerNpc("cidadao", terra, bio344.Pos + new Vec2(ZoneCollision.TileSize * 0.9f, 0), 0x0344_0001UL);
				if (cidadao344 != null)
				{
					cidadao344.Cerebro = null;
					Nocautear(cidadao344);
					AoLado344(bio344, cidadao344);
					_prontoAbsorver.Remove(bio344.Id);
					UsarHabilidade(bio344, "absorver");
					AdiantoDoRelogioDeTeste += (long)(Jandirus.Core.Races.BioAndroids.SegundosDaExecucao * 1000) + 50;
					TickDasExecucoesDoBio();
					TirarOsNpcsMortos();
				}
				Checa("(o pedido 344) 11b. CONTRA-EXEMPLO: o CIDADAO caido bebido pelo mesmo bio custa karma e reputacao -- a regua de cima mede de "
					  + "verdade",
					  cidadao344 != null && cidadao344.Ficha.dead && bio344.Karma < karmaCidadao344 && RepTotal344(bio344) < repCidadao344,
					  $"morto {cidadao344?.Ficha.dead}; karma {karmaCidadao344} -> {bio344.Karma}; reputacao {repCidadao344:0} -> {RepTotal344(bio344):0}");

				// 11c. o MAJIN devora o vilao derrotado e caido: o poder emprestado entra, e o karma e a reputacao dele ficam
				ServerPlayer? v344c = VilaoNovo344();
				int karmaMajin344 = majin344.Karma;
				double repMajin344 = RepTotal344(majin344), emprestado344 = majin344.Ficha.majin_absorb_bp;
				List<string> doMajin344 = [];
				if (v344c != null)
				{
					majin344.Ficha.BP = Math.Max(majin344.Ficha.BP, v344c.Ficha.BP);   // (o pedido 343) dentro do teto de 3x
					Nocautear(v344c);
					AoPerderALuta(v344c, pl, morreu: false);
					TickDosViloes();
					AoLado344(majin344, v344c);
					_prontoAbsorver.Remove(majin344.Id);
					doMajin344 = Ouvir(() => UsarHabilidade(majin344, "absorver"));
					TirarOsNpcsMortos();
				}
				Checa("(o pedido 344) 11c. **O MAJIN DEVORA O VILAO CAIDO SEM PERDER KARMA NEM REPUTACAO**: o tique dos viloes passou e ele continuou "
					  + "no chao; devorado, o poder emprestado entra -- e o karma e a reputacao do Majin ficam onde estavam",
					  v344c != null && v344c.Ficha.dead && v344c.SumiuAbsorvido && majin344.Ficha.majin_absorb_bp > emprestado344
					  && majin344.Karma == karmaMajin344 && RepTotal344(majin344) == repMajin344,
					  $"nasceu {v344c != null}; morto {v344c?.Ficha.dead}; emprestado {emprestado344:0} -> {majin344.Ficha.majin_absorb_bp:0}; karma "
					  + $"{karmaMajin344} -> {majin344.Karma}; reputacao {repMajin344:0} -> {RepTotal344(majin344):0}; {Ultimos(doMajin344)}");
			}
			finally
			{
				AdiantoDoRelogioDeTeste = relogio344;
				foreach (ServerPlayer caido344 in ViloesDePe()) if (caido344.Ficha.KO) caido344.Combate?.Levantar();
				EncerrarOsEventos();
				foreach (ServerPlayer a344 in absorvedores344)
				{
					foreach (Dictionary<string, double> livro344 in _reputacao.Values) livro344.Remove(a344.Conta);
					_nomesDaReputacao.Remove(a344.Conta);
					_execucoesDoBio.Remove(a344.Id);
					CuspirTodosDoMajin(a344.Id, "");
					_prontoAbsorver.Remove(a344.Id);
					a344.Peer = null;
					RemoverNpc(a344);
					forjados.Remove(a344);
				}
				if (cidadao344 != null && _players.ContainsKey(cidadao344.Id)) RemoverNpc(cidadao344);
				SalvarReputacao();
				SorteioDaChaveDeTeste = null;
			}

			// ---------------------------------------------------------------- 12. (2026-12-11, o pedido 365) nunca dentro de base de jogador
			// O dono: *"n deixe q viloes spawnem dentro da base de jogadores, eles so podem spawnar fora mas podem tentar invadir"*. Uma base
			// de verdade na Terra, pelo `GuardarBloco` (so a lista: nada no mapa, nada no disco), na conta `bancada_vilao_base`, e o
			// `LugarDeVilao` de producao. A BASE E DESENHADA PELAS VAGAS: um ziguezague de piso cuja caixa, com os 4 tiles de folga, e
			// EXATAMENTE a caixa dos pontos finais (os do `PontoLivrePerto`) de toda a faixa e da reserva mais proxima -- e um bloco solto
			// no ponto mais longe da reserva. O lugar certo fica um so, sabido antes: a reserva mais proxima fora da base. A regua nao
			// depende do `_rng` (que a bancada nao controla), e a base de antes da Terra (se o disco tinha uma) sai durante a familia e volta.
			GD.Print("[viloes] -- 12) o vilao nao nasce dentro de base de jogador, so fora (o pedido 365) --");
			EncerrarOsEventos();
			_bases.Remove(terra.Hash, out BaseDaZona? deAntes365);
			try { Familia365(); }
			finally
			{
				VilaoNasceNaBaseDeTeste = false;
				if (_bases.TryGetValue(terra.Hash, out BaseDaZona? zf365))
					foreach (BlocoDePe bf365 in zf365.Celulas.Values.ToList()) EsquecerBloco(zf365, bf365);
				_bases.Remove(terra.Hash);
				if (deAntes365 != null) _bases[terra.Hash] = deAntes365;
				EncerrarOsEventos();
			}

			void Familia365()
			{
				// A MONTAGEM, pelas contas do `LugarDeVilao`: a mesma lista de vagas, a mesma distancia, o mesmo `PontoLivrePerto`
				BlocoDef? piso365 = Bloco(ClasseDeBloco.Piso);
				(ZoneCollision Mapa, Habitat H)? chao365 = ChaoDeVilao(terra);
				ZoneCollision? mapa365 = chao365?.Mapa;
				List<Vec2> gente365 = [.. ZoneList(terra.Hash).Where(q365 => EhJogador(q365) && !q365.Ficha.dead).Select(q365 => q365.Pos)];
				List<Vec2> faixa365 = [];
				List<(Vec2 Ponto, float Dist)> alem365 = [];
				if (chao365 is { } c365 && gente365.Count > 0)
				{
					float min365 = VilaoAvulso.DistanciaMinTiles * ZoneCollision.TileSize;
					float max365 = VilaoAvulso.DistanciaMaxTiles * ZoneCollision.TileSize;
					for (ulong l365 = 1; l365 <= (ulong)c365.H.Vagas; l365++)
					{
						(int vx365, int vy365) = c365.H.Vaga(l365);
						Vec2 centro365 = c365.Mapa.CentroDaCelula(vx365, vy365);
						float perto365 = float.MaxValue;
						foreach (Vec2 g365 in gente365) perto365 = Math.Min(perto365, (g365 - centro365).Length);
						if (perto365 < min365) continue;
						if (perto365 <= max365) faixa365.Add(c365.Mapa.PontoLivrePerto(centro365));
						else alem365.Add((c365.Mapa.PontoLivrePerto(centro365), perto365));
					}
				}
				static (int X, int Y) Celula365(Vec2 p365) =>
					((int)MathF.Floor(p365.X / ZoneCollision.TileSize), (int)MathF.Floor(p365.Y / ZoneCollision.TileSize));
				// a reserva mais proxima (a primeira, no empate -- como no `LugarDeVilao`) e a mais longe
				int iPerto365 = -1, iLonge365 = -1;
				for (int i365 = 0; i365 < alem365.Count; i365++)
				{
					if (iPerto365 < 0 || alem365[i365].Dist < alem365[iPerto365].Dist) iPerto365 = i365;
					if (iLonge365 < 0 || alem365[i365].Dist > alem365[iLonge365].Dist) iLonge365 = i365;
				}
				// A CAIXA DO QUE A BASE COBRE: os pontos finais de toda a faixa e da reserva mais proxima
				List<(int X, int Y)> cobertas365 = [.. faixa365.Select(Celula365)];
				if (iPerto365 >= 0) cobertas365.Add(Celula365(alem365[iPerto365].Ponto));
				(int X0, int Y0, int X1, int Y1) s365 = cobertas365.Count == 0 ? (0, 0, -1, -1)
					: (cobertas365.Min(k365 => k365.X), cobertas365.Min(k365 => k365.Y), cobertas365.Max(k365 => k365.X), cobertas365.Max(k365 => k365.Y));
				// O ZIGUEZAGUE: a caixa de cima menos os 4 tiles da folga, de ponta a ponta, cada passo pela quina (um bloco encosta no
				// seguinte so pela quina: pela vizinhanca de 8 e UMA base; pela de 4 seriam dezenas)
				const int folga365 = 4;   // a folga da regra, escrita aqui: o mutante que muda a constante do Core nao muda a bancada
				int ax365 = s365.X0 + folga365, ay365 = s365.Y0 + folga365, bx365 = s365.X1 - folga365, by365 = s365.Y1 - folga365;
				int wx365 = bx365 - ax365, wy365 = by365 - ay365;
				static int Dente365(int passo365, int largura365) =>
					passo365 % (2 * largura365) <= largura365 ? passo365 % (2 * largura365) : 2 * largura365 - passo365 % (2 * largura365);
				List<(int X, int Y)> zigue365 = [];
				if (wx365 >= 2 && wy365 >= 2)
				{
					if (wx365 >= wy365)
						for (int t365 = 0; t365 <= wx365; t365++) zigue365.Add((ax365 + t365, ay365 + Dente365(t365, wy365)));
					else
						for (int t365 = 0; t365 <= wy365; t365++) zigue365.Add((ax365 + Dente365(t365, wx365), ay365 + t365));
				}
				// O BLOCO SOLTO no ponto final da reserva mais longe; e a conta da bancada do que a base cobre (a caixa, ou 4 tiles do solto)
				(int X, int Y) solto365 = iLonge365 >= 0 ? Celula365(alem365[iLonge365].Ponto) : (0, 0);
				bool Coberto365((int X, int Y) cel365) =>
					(cel365.X >= s365.X0 && cel365.X <= s365.X1 && cel365.Y >= s365.Y0 && cel365.Y <= s365.Y1)
					|| Math.Max(Math.Abs(cel365.X - solto365.X), Math.Abs(cel365.Y - solto365.Y)) <= folga365;
				// O LUGAR CERTO: a reserva mais proxima (a primeira, no empate) cujo ponto final fica FORA da base desenhada -- e a ultima
				// fora dela, na ordem das vagas (a que o laco sem o "so quem ganha da melhor" escolheria)
				int iCerto365 = -1, iUltimo365 = -1;
				for (int i365 = 0; i365 < alem365.Count; i365++)
				{
					if (Coberto365(Celula365(alem365[i365].Ponto))) continue;
					if (iCerto365 < 0 || alem365[i365].Dist < alem365[iCerto365].Dist) iCerto365 = i365;
					iUltimo365 = i365;
				}
				Vec2 certo365 = iCerto365 >= 0 ? alem365[iCerto365].Ponto : Vec2.Zero;
				bool NaFaixa365(Vec2? talvez365) => talvez365 is { } ponto365 && faixa365.Exists(f365 => Vec2.Distance(f365, ponto365) < 0.5f);
				bool ForaDoMiolo365(Vec2 v365) =>
					Celula365(v365) is var cm365 && (cm365.X < ax365 || cm365.X > bx365 || cm365.Y < ay365 || cm365.Y > by365);
				bool LongeDoZigue365(Vec2 v365) =>
					Celula365(v365) is var cz365 && zigue365.TrueForAll(z365 => Math.Max(Math.Abs(cz365.X - z365.X), Math.Abs(cz365.Y - z365.Y)) > folga365);
				string Onde365(Vec2? o365) => o365 is { } w365 ? $"({w365.X:0}, {w365.Y:0})" : "nulo";

				List<string> falta365 = [];
				if (piso365 == null) falta365.Add("o catalogo nao tem bloco de piso");
				if (chao365 == null) falta365.Add("a Terra nao tem chao de vilao (o mapa ou o habitat)");
				if (gente365.Count == 0) falta365.Add("ninguem vivo na Terra");
				if (faixa365.Count == 0 || iPerto365 < 0) falta365.Add($"a faixa tem {faixa365.Count} vaga(s) e a reserva {alem365.Count}");
				else
				{
					if (wx365 < 2 || wy365 < 2) falta365.Add($"a caixa da faixa e pequena pro ziguezague ({wx365 + 1} x {wy365 + 1} tiles por dentro)");
					if (solto365.X >= s365.X0 - 5 && solto365.X <= s365.X1 + 5 && solto365.Y >= s365.Y0 - 5 && solto365.Y <= s365.Y1 + 5)
						falta365.Add($"o bloco solto {solto365} fica a menos de 6 tiles da caixa da faixa");
					if (iCerto365 < 0) falta365.Add("nenhuma reserva fora da base desenhada");
					else if (iUltimo365 == iCerto365 || Vec2.Distance(alem365[iUltimo365].Ponto, certo365) < 0.5f)
						falta365.Add("a ultima reserva fora da base e o proprio lugar certo (o mutante 365.3 ficaria sem contra-exemplo)");
					if (!faixa365.Exists(ForaDoMiolo365))
						falta365.Add("nenhuma vaga da faixa fora da caixa do ziguezague (o 365.10 e o 365.11 ficariam sem contra-exemplo)");
					if (!faixa365.Exists(LongeDoZigue365))
						falta365.Add("nenhuma vaga da faixa a mais de 4 tiles do ziguezague (o 365.12 ficaria sem contra-exemplo)");
				}
				bool montou365 = falta365.Count == 0;
				Checa("(montagem 12) (o pedido 365) a Terra tem chao de vilao e gente; a faixa e a reserva tem vagas; e a base desenhada pelas "
					  + "vagas separa um lugar certo so (o ziguezague cobre a faixa e a reserva mais proxima, o bloco solto fica longe)",
					  montou365, montou365
						  ? $"faixa {faixa365.Count} vaga(s), reserva {alem365.Count}; caixa ({s365.X0},{s365.Y0})-({s365.X1},{s365.Y1}); "
							+ $"ziguezague de {zigue365.Count} blocos; solto em {solto365}; lugar certo {Onde365(certo365)}"
						  : string.Join("; ", falta365));
				if (!montou365) return;

				BlocoDePe Erguer365(int ex365, int ey365)
				{
					var novo365 = new BlocoDePe
					{
						Tipo = piso365!.Id, Def = piso365!, ZonaTipo = terra.Kind, ZonaNome = terra.Name, ZonaSeed = terra.Seed,
						X = ex365, Y = ey365, DonoConta = "bancada_vilao_base", DonoNome = "Base da bancada",
					};
					GuardarBloco(novo365);
					return novo365;
				}

				// 12a. so o bloco solto, la no fim da reserva: o vilao nasce na faixa de sempre
				Erguer365(solto365.X, solto365.Y);
				Vec2? lugarA365 = LugarDeVilao(terra);
				Checa("12a. (o pedido 365) UMA BASE LONGE NAO MUDA NADA: com um bloco so, la no fim da reserva, o vilao nasce na faixa de "
					  + "sempre (de 10 a 30 tiles de quem esta no planeta)", NaFaixa365(lugarA365), Onde365(lugarA365));

				// 12b. o ziguezague: a faixa inteira e a reserva mais proxima ficam dentro de base
				List<BlocoDePe> ziguezague365 = [.. zigue365.Select(zz365 => Erguer365(zz365.X, zz365.Y))];
				Vec2? lugarB365 = LugarDeVilao(terra);
				Checa("12b. (o pedido 365) **A FAIXA TODA DENTRO DE BASE: O VILAO NASCE FORA, NO LUGAR CERTO** -- a reserva mais proxima cujo "
					  + "ponto cai fora da base (e nao nulo, e nao dentro)",
					  lugarB365 is { } pb365 && Vec2.Distance(pb365, certo365) < 0.5f, $"{Onde365(lugarB365)}; o certo {Onde365(certo365)}");

				// 12c. as caixas: duas (o ziguezague e o solto), e guardadas -- a segunda pergunta com a base parada nao refaz a conta
				BaseDaZona? daTerra365 = _bases.GetValueOrDefault(terra.Hash);
				bool dentroAntes365 = DentroDeBase(terra, certo365);
				List<(int X0, int Y0, int X1, int Y1)>? caixas365 = daTerra365?.Caixas;
				bool dentroDepois365 = DentroDeBase(terra, certo365);
				Checa("12c. (o pedido 365) AS CAIXAS: o ziguezague (encostado pela quina) e UMA base -- a caixa da faixa menos a folga -- e o "
					  + "bloco solto e outra; o lugar certo fica fora das duas; e a segunda pergunta com a base parada usa as MESMAS caixas",
					  !dentroAntes365 && !dentroDepois365 && caixas365 != null && ReferenceEquals(caixas365, daTerra365?.Caixas)
					  && caixas365.Count == 2 && caixas365.Contains((ax365, ay365, bx365, by365))
					  && caixas365.Contains((solto365.X, solto365.Y, solto365.X, solto365.Y)),
					  $"{(caixas365 is { } lc365 ? string.Join(" ", lc365) : "sem caixas")}; a mesma lista "
					  + $"{ReferenceEquals(caixas365, daTerra365?.Caixas)}; dentro {dentroAntes365}/{dentroDepois365}");

				// 12d. pelo tique de producao: na hora, o vilao NASCE no lugar certo, e o planeta e avisado como sempre
				EncerrarOsEventos();
				VencerORelogio(terra);
				List<string> falas365 = Ouvir(TickDosViloes);
				ServerPlayer? nasceu365 = ViloesDePe().FirstOrDefault(v365 => v365.Zone.Equals(terra));
				Checa("12d. (o pedido 365) **PELO TIQUE DE VERDADE: NA HORA O VILAO NASCE** (o evento nao some) no lugar certo, fora da base, "
					  + "e o planeta e avisado como sempre (pra que lado e a quantos passos)",
					  nasceu365 != null && Vec2.Distance(nasceu365.Pos, certo365) < 0.5f && Disse(falas365, "VIL\u00c3O APARECEU")
					  && Disse(falas365, "passos a"),
					  $"{(nasceu365 == null ? "nao nasceu" : Onde365(nasceu365.Pos))}; {Ultimos(falas365)}");
				EncerrarOsEventos();

				// 12e. o defeito injetado: a mesma base, e o jogo de antes (a base nao e perguntada)
				Vec2? lugarE365;
				VilaoNasceNaBaseDeTeste = true;
				try { lugarE365 = LugarDeVilao(terra); }
				finally { VilaoNasceNaBaseDeTeste = false; }
				Checa("12e. (o pedido 365) (defeito injetado: o jogo de antes, `VilaoNasceNaBaseDeTeste`) com a mesma base, o vilao nasce "
					  + "DENTRO dela, na faixa -- a regua 12b sabe reprovar",
					  NaFaixa365(lugarE365) && lugarE365 is { } pe365 && Coberto365(Celula365(pe365)), Onde365(lugarE365));

				// 12f. o ziguezague desmanchado (o solto fica): o vilao volta a nascer na faixa -- as caixas guardadas se refazem
				if (_bases.GetValueOrDefault(terra.Hash) is { } zt365)
					foreach (BlocoDePe d365 in ziguezague365) EsquecerBloco(zt365, d365);
				Vec2? lugarF365 = LugarDeVilao(terra);
				Checa("12f. (o pedido 365) A BASE DESMANCHADA LIBERA O LUGAR: sem o ziguezague (o bloco solto fica), o vilao volta a nascer "
					  + "na faixa -- as caixas guardadas se refazem quando a base muda", NaFaixa365(lugarF365), Onde365(lugarF365));

				// 12g. um anel de blocos na borda do mapa: a caixa dele e o mapa inteiro, e nenhuma vaga fica fora
				int anel365 = 0;
				if (mapa365 != null)
				{
					for (int rx365 = 0; rx365 < mapa365.Width; rx365++)
					{
						Erguer365(rx365, 0);
						Erguer365(rx365, mapa365.Height - 1);
						anel365 += 2;
					}
					for (int ry365 = 1; ry365 < mapa365.Height - 1; ry365++)
					{
						Erguer365(0, ry365);
						Erguer365(mapa365.Width - 1, ry365);
						anel365 += 2;
					}
				}
				Vec2? lugarG365 = LugarDeVilao(terra);
				Checa("12g. (o pedido 365) TUDO DENTRO DE BASE: com um anel de blocos na borda do mapa (a caixa dele e o mapa inteiro) nenhuma "
					  + "vaga fica fora -- o vilao NAO nasce (nulo; o log diz por que), nem dentro", anel365 > 0 && lugarG365 == null,
					  $"{anel365} blocos no anel; {Onde365(lugarG365)}");

				// 12h. a conta pura (Core): a folga de 4 tiles com a borda dentro, e a base pela vizinhanca de 8
				List<(int X0, int Y0, int X1, int Y1)> umaCelula365 = [(0, 0, 0, 0)];
				List<(int X0, int Y0, int X1, int Y1)> tres365 = VilaoAvulso.CaixasDasBases([(0, 0), (1, 1), (9, 9)]);
				Checa("12h. (o pedido 365) A CONTA PURA (Core): a folga e de 4 tiles, a borda dela conta como dentro e o 5o tile ja e fora; e "
					  + "dois blocos encostados pela quina sao UMA base, o de longe e outra",
					  VilaoAvulso.MargemDaBaseTiles == 4
					  && VilaoAvulso.DentroDeBase(umaCelula365, 4, -4, 4) && VilaoAvulso.DentroDeBase(umaCelula365, -4, 4, 4)
					  && !VilaoAvulso.DentroDeBase(umaCelula365, 5, 0, 4) && !VilaoAvulso.DentroDeBase(umaCelula365, 0, -5, 4)
					  && !VilaoAvulso.DentroDeBase(umaCelula365, -5, 0, 4) && !VilaoAvulso.DentroDeBase(umaCelula365, 0, 5, 4)
					  && tres365.Count == 2 && tres365.Contains((0, 0, 1, 1)) && tres365.Contains((9, 9, 9, 9)),
					  $"folga {VilaoAvulso.MargemDaBaseTiles}; as caixas de (0,0) (1,1) (9,9): {string.Join(" ", tres365)}");
			}

			// ---------------------------------------------------------------- 8. o mundo gerado (2026-10-23)
			GD.Print("[viloes] -- 8) o mundo gerado: o vilao vem de fora (o sorteio estourava dentro do tique) --");
			// UM MUNDO GERADO DE VERDADE, pelo caminho de producao (a encomenda e a colheita da thread -- os ajudantes da bancada da
			// conquista), com um explorador de 5 mil nele. Antes de 2026-10-23 a pool de racas do vilao saia VAZIA la (ninguem tem berco em
			// mundo gerado) e o `Sortear` estourava dentro do tique, a cada 12-30 min, em todo mundo gerado com gente.
			// (2026-12-07, o pedido 313) UM MUNDO COM CIVILIZACAO, DE PROPOSITO: so ele (e o Yardrat) recebe vilao -- o dono: *"faca q n tenha
			// como spawnar villao aleatorio em planeta sem civilizacao"*. O primeiro da seed de fabrica (`MundoCivilizadoDeTeste`, o mesmo em
			// toda rodada), e nao o primeiro mundo sorteado em volta da Terra: esse muda com o universo da rodada, e 85% deles nao tem civilizacao.
			PlanetaNoEspaco? mundo = MundoCivilizadoDeTeste()?.Planeta;
			ZoneKey? gerado = mundo is { } mg ? ZonaGeradaPronta(mg) : null;
			Checa("(montagem) um mundo GERADO COM CIVILIZACAO (o pedido 313), vivo no servidor, que recebe vilao e tem chao pra ele (vagas no habitat)",
				  gerado is { } g0 && Civilizacao.Tem(g0) && RecebeVilao(g0) && HabitatDaZona(g0) is { Vagas: > 0 },
				  $"{mundo?.Nome ?? "nenhum mundo com civilizacao na seed de fabrica"}; vagas {(gerado is { } g1 ? HabitatDaZona(g1)?.Vagas : null)}");
			if (gerado is not { } zg) return;
			Forjar("Explorador", zg, PontoDeNascimento(zg), 5_000);
			TickDosViloes();        // o relogio do mundo gerado comeca
			VencerORelogio(zg);
			Exception? estouro = null;
			try { TickDosViloes(); }
			catch (Exception e) { estouro = e; }
			ServerPlayer? forasteiro = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(zg));
			Checa("**27d. NUM MUNDO GERADO COM CIVILIZACAO O VILAO NASCE** (o pedido 313), e o tique nao estoura", estouro == null && forasteiro != null,
				  estouro != null ? $"o tique estourou: {estouro.Message}" : forasteiro == null ? "nao nasceu" : $"{forasteiro.Name} em {zg.Name}");
			Checa("27e. ...e ele vem DE FORA: um Alien (a raca sem lar do DM, a da tropa do Freeza) -- ninguem tem berco num mundo gerado",
				  forasteiro?.Race == "Alien", forasteiro?.Race ?? "ninguem");
			Checa("27f. ...com a forca de QUEM ESTA LA -- o Explorador, 5.000 --, e nao a do servidor",
				  forasteiro != null && NaFaixa(forasteiro.Ficha.BP, 5_000), $"BP {forasteiro?.Ficha.BP:N0}; a do servidor daria {MediaDoServidor():N0}");

			// O CONTRA-EXEMPLO: a pool vazia de antes
			EncerrarOsEventos();
			Exception? comODefeito = null;
			VilaoAvulso.ForasteiroSemRacaDeTeste = true;
			try { VencerORelogio(zg); TickDosViloes(); }
			catch (Exception e) { comODefeito = e; }
			finally { VilaoAvulso.ForasteiroSemRacaDeTeste = false; }
			Checa("(defeito injetado: a pool vazia de antes) o sorteio ESTOURA dentro do tique (`nenhuma raca tem berco`) e nenhum vilao nasce no mundo gerado -- a regua 27d REPROVA",
				  comODefeito is InvalidOperationException && comODefeito.Message.Contains("nenhuma raca tem berco") && !ViloesDePe().Exists(v => v.Zone.Equals(zg)),
				  comODefeito?.Message ?? "nao estourou");

			// ---------------------------------------------------------------- 10. (2026-12-07, o pedido 313) so planeta com civilizacao
			// O dono: *"faca q n tenha como spawnar villao aleatorio em planeta sem civilizacao, oq pode acontecer no maximo e coincidentemente
			// um fugitivo da patrulha galatica ir pro mesmo planeta q vc ta isolado, mas n seria algo comum"*. Um mundo sorteado SEM
			// civilizacao, achado na seed de fabrica (como o COM civilizacao da familia 8: o mesmo em toda rodada), com um jogador vivo isolado
			// nele e o relogio vencido -- pelo tique de producao.
			GD.Print("[viloes] -- 10) o vilao aleatorio so em planeta com civilizacao (o pedido 313) --");
			EncerrarOsEventos();
			PlanetaNoEspaco? ermo = MundoSemCivilizacaoDeTeste();
			ZoneKey? deserto = ermo is { } me ? ZonaGeradaPronta(me) : null;
			Checa("(montagem) (o pedido 313) um mundo GERADO SEM CIVILIZACAO (o primeiro da seed de fabrica), vivo, com chao pra um vilao",
				  deserto is { } d0 && !Civilizacao.Tem(d0) && d0.Name != Yardrat.Nome && HabitatDaZona(d0) is { Vagas: > 0 },
				  $"{ermo?.Nome ?? "nenhum mundo sem civilizacao na seed de fabrica"}; vagas {(deserto is { } d1 ? HabitatDaZona(d1)?.Vagas : null)}");
			if (deserto is not { } zd) return;
			Forjar("Isolado", zd, PontoDeNascimento(zd), 5_000);
			TickDosViloes();        // o relogio deste mundo comecaria aqui, se ele recebesse vilao
			VencerORelogio(zd);
			TickDosViloes();
			ServerPlayer? noErmo = ViloesDePe().FirstOrDefault(v => v.Zone.Equals(zd));
			Checa("313a. (o pedido 313) MUNDO SORTEADO SEM CIVILIZACAO NAO RECEBE VILAO -- com um jogador vivo isolado la e o relogio vencido, o tique nao poe ninguem",
				  !RecebeVilao(zd) && noErmo == null, noErmo == null ? zd.Name : $"{noErmo.Name} nasceu em {zd.Name}");

			// O YARDRAT DE VERDADE deste universo (a orbita vizinha a de Namek, `Core/World/Yardrat.cs`): fora do `Civilizacao.Tem`, com povo e mestre
			PlanetaNoEspaco namek = Espaco.PreFeitos().First(p => p.Nome == Yardrat.Vizinho);
			ZoneKey? yardrat = Sistemas.Em(SeedDoUniverso, namek.Pos) is { OrbitaDoYardrat: >= 0 } sy
				? ZoneKey.Procedural(Yardrat.Nome, sy.Planeta(sy.OrbitaDoYardrat).Seed) : null;
			Checa("313b. (o pedido 313) O YARDRAT RECEBE -- ele nao tem civilizacao sorteada, mas tem povo e mestre proprios",
				  yardrat is { } zy && !Civilizacao.Tem(zy) && RecebeVilao(zy), yardrat?.Name ?? "o sistema de Namek sem Yardrat");
			Checa("313c. (o pedido 313) O ESPACO NAO RECEBE -- ele tambem e uma zona sorteada, e nao tem civilizacao",
				  !RecebeVilao(ZonaDoEspaco), ZonaDoEspaco.Name);
			Checa("313d. (o pedido 313) OS PRE-FEITOS CONTINUAM COMO ERAM -- a Terra (com povo) recebe, e Arconia (sem povo) nao",
				  RecebeVilao(terra) && !RecebeVilao(ZoneKey.Premade("Arconia")), terra.Name);

			// A RESERVA DOS VILOES SOLTOS (`SortearPlanetaDeInvasao`) com a lista de planetas com povo VAZIA -- o caso que o universo de verdade
			// quase nunca produz (os seis pre-feitos povoados mortos e nenhum mundo civilizado em volta). O Isolado esta num mundo sorteado sem
			// civilizacao e Arconia esta viva: a reserva de antes os sortearia.
			var daReserva = new List<ZoneKey>();
			for (int i = 0; i < 40; i++)
			{
				SorteioDoPlanetaDeTeste = i;
				if (SortearPlanetaDeInvasao(null, []) is { } zr) daReserva.Add(zr);
			}
			SorteioDoPlanetaDeTeste = 0;
			ZoneKey? comPovoNaLista = SortearPlanetaDeInvasao(null, [terra]);
			SorteioDoPlanetaDeTeste = null;
			Checa("313e. (o pedido 313) SEM PLANETA COM POVO A RESERVA DOS VILOES SOLTOS NAO DEVOLVE NENHUM -- nem Arconia, nem o mundo sem civilizacao do Isolado",
				  daReserva.Count == 0, string.Join(", ", daReserva.Select(zz => zz.Name).Distinct()));
			Checa("313f. (o pedido 313) ...e com um planeta com povo na lista, e ele que sai (o sorteio de sempre)",
				  comPovoNaLista is { } cp && cp.Equals(terra), comPovoNaLista?.Name ?? "nenhum");
		}
		catch (Exception e)
		{
			Checa("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			VilaoPagaDeNovoDeTeste = false;
			VilaoNaoPagaZeniDeTeste = false;
			ChaveEmTodoPlanetaDeTeste = false;
			SorteioDaChaveDeTeste = null;
			VilaoPelaMediaDoServidorDeTeste = false;
			VilaoAvulso.ForasteiroSemRacaDeTeste = false;
			SorteioDoPlanetaDeTeste = null;   // (o pedido 313) a reserva dos viloes soltos, na familia 10
			VilaoNasceNaBaseDeTeste = false;   // (2026-12-11, o pedido 365) o defeito injetado da familia 12
			pl.Ficha.Zeni = zeniDeAntes;
			pl.Ficha.BP = bpDeAntes;
			VilaoAvulso.Ligado = ligadoDeAntes;
			SorteioDoVilaoDeTeste = null;
			foreach (ServerPlayer v in ViloesDePe()) RemoverNpc(v);
			_viloes.Clear();
			_proximoVilao.Clear();
			foreach (ServerPlayer f in forjados)
			{
				// O `Peer` EMPRESTADO VOLTA ANTES DE O CORPO SAIR: `RemoverNpc` recusa corpo com dono.
				f.Peer = null;
				RemoverNpc(f);
			}
			pl.Karma = karmaDeAntes;
			if (entrouPelaBancada) daZona.Remove(pl);   // o `Entrar` o poe de volta, na linha dele

			// O PLACAR SAI DAQUI, e nao depois do bloco: a bancada tem saidas no meio (montagem que falhou), e
			// sem placar o lancador fica esperando o prazo inteiro.
			GD.Print($"[viloes] ================ {ok} OK, {falhou} FALHA(S) ================");
		}
	}

	/// <summary>
	/// (2026-12-07, o pedido 313) O MUNDO SORTEADO SEM CIVILIZACAO DA BANCADA: o primeiro da seed de fabrica (`SementeLegada`, o mesmo em
	/// toda rodada) sem civilizacao, que nao e o Yardrat, com gravidade ate 2x e lado pequeno -- a varredura do `MundoCivilizadoDeTeste`.
	/// </summary>
	private static PlanetaNoEspaco? MundoSemCivilizacaoDeTeste()
	{
		for (int i = 2; i <= 600; i++)
		{
			if (Sistemas.Do(SementeLegada, i * 2, i * 3 + 1) is not { Ancorado: false } sistema) continue;
			foreach (PlanetaNoEspaco p in sistema.Planetas())
			{
				if (p.Premade || Civilizacao.Tem(p) || p.Nome == Yardrat.Nome) continue;
				MundoProcedural m = MundoProcedural.DaSeed(p.Seed, p.Nome);
				if (m.Gravidade <= 2 && m.Lado <= 256) return p;
			}
		}
		return null;
	}
}
