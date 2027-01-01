# ER 図

Project Hub の DB 設計のたたき台です。テーブルを変えるときは、先にこの図を直して合意し、その後に `api/Domain/Entities.cs` と `api/Data/AppDbContext.cs` を変更します。

- 図の列名は、PostgreSQL 上の名前ではなく C# のプロパティ名で書いています
- 「追加 A」はデモまでに、「追加 B」はデモの後に足す提案です。どちらもまだ実装していません
- 印のないものは、現在の実装にあるものです

## 全体図

```mermaid
erDiagram
    Workspace ||--o{ Team : "持つ"
    Team ||--o{ TeamMembership : "所属"
    UserAccount ||--o{ TeamMembership : "所属"
    UserAccount ||--o{ PersonalAccessToken : "発行"
    Team ||--o{ Project : "持つ"
    Project ||--o{ BoardStatus : "列"
    Project ||--o{ Label : "持つ"
    Project ||--o{ Issue : "持つ"
    UserAccount |o--o{ Issue : "担当"
    Issue ||--o{ IssueLabel : "付与"
    Label ||--o{ IssueLabel : "付与"
    Project ||--o{ Sprint : "追加 B"
    Sprint |o--o{ Issue : "追加 B"
    Issue ||--o{ IssueActivity : "追加 B"
    UserAccount |o--o{ IssueActivity : "追加 B"
    Issue ||--o{ IssueComment : "追加 B"
    UserAccount |o--o{ IssueComment : "追加 B"

    Workspace {
        string Id PK
        string Name
    }
    Team {
        string Id PK
        string WorkspaceId FK
        string Name
        string Key "WorkspaceId と組で一意"
    }
    TeamMembership {
        string TeamId PK, FK
        string UserId PK, FK
        string Role "owner / member"
    }
    UserAccount {
        string Id PK
        string Email
        string NormalizedEmail UK
        string PasswordHash
        string DisplayName
    }
    PersonalAccessToken {
        string Id PK
        string UserId FK
        string Name
        string Hash UK
        string[] Scopes
        datetime CreatedAt
        datetime LastUsedAt
        datetime ExpiresAt "NULL 可"
        datetime RevokedAt "NULL 可"
    }
    Project {
        string Id PK
        string TeamId FK
        string Name
        string Key "TeamId と組で一意"
        bool Archived
    }
    BoardStatus {
        string Id PK
        string ProjectId FK
        string Key "ProjectId と組で一意"
        string Name
        int Order
        string Category "追加 A: todo / active / done"
    }
    Label {
        string Id PK
        string ProjectId FK
        string Name "ProjectId と組で一意"
        string Color
    }
    Issue {
        string Id PK
        string TeamId "外部キーなし"
        string ProjectId FK
        string Identifier "ProjectId と組で一意"
        string Title
        string DescriptionHtml
        string State "open / closed"
        string StatusKey "外部キーなし"
        string Order
        string AssigneeUserId FK "NULL 可"
        datetime StartsAt "NULL 可"
        datetime TargetDate "NULL 可"
        datetime CreatedAt
        datetime UpdatedAt
        string Priority "追加 A"
        string SprintId FK "追加 B, NULL 可"
        int StoryPoints "追加 B, NULL 可"
    }
    IssueLabel {
        string IssueId PK, FK
        string LabelId PK, FK
    }
    Sprint {
        string Id PK "追加 B"
        string ProjectId FK
        string Name
        datetime StartsAt
        datetime EndsAt
    }
    IssueActivity {
        string Id PK "追加 B"
        string IssueId FK
        string ActorUserId FK "NULL 可"
        string Type "created / moved など"
        string FromValue "NULL 可"
        string ToValue "NULL 可"
        datetime CreatedAt
    }
    IssueComment {
        string Id PK "追加 B"
        string IssueId FK
        string AuthorUserId FK "NULL 可"
        string BodyHtml
        datetime CreatedAt
        datetime UpdatedAt
    }
```

## 追加する理由

| 区分 | 追加するもの           | 使う場所                                                                     |
| ---- | ---------------------- | ---------------------------------------------------------------------------- |
| A    | `Issue.Priority`       | 優先度の高いタスク、かんばんボード。値は critical / high / medium / low      |
| A    | `BoardStatus.Category` | 複数プロジェクトの集計。列の名前が違っても、未着手、作業中、完了で数えられる |
| B    | `Sprint`、`SprintId`   | スプリント進捗、バーンダウンチャート                                         |
| B    | `Issue.StoryPoints`    | スプリント進捗、バーンダウンチャート                                         |
| B    | `IssueActivity`        | 最近のアクティビティ、前回比、バーンダウンチャートの日ごとの推移             |
| B    | `IssueComment`         | 課題の詳細でのコメント                                                       |

「レビュー」の列は `BoardStatus` の行を増やせば表現できるため、テーブルの変更は不要です。

## 決めたいこと

- **追加の範囲**: スプリント系はデモでは mock のまま見せる前提で「追加 B」にした。実データで見せるなら A に移す
- **`Issue.StatusKey`**: 文字列で `BoardStatus.Key` を指しており、外部キーがない。存在しない状態は API 側の確認だけで防いでいる。`StatusId` の外部キーに変えるか
- **`Issue.TeamId`**: `Project.TeamId` から求められる値を重複して持つ。プロジェクトのチームを変えるとずれるため、残すか外すか
- **`Issue.State`**: 課題の移動時に、移動先の `StatusKey` が `done` なら closed、それ以外は open に更新している。`BoardStatus.Category` を入れるなら、そこから求める形にして外せるか
- **スキーマの更新方法**: 現在の `EnsureCreated` は、作成済みの DB にテーブルや列を追加しない。共有 DB を使うなら、変更のたびに作り直すか、EF Core migration へ移るかを決める
