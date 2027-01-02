# ER 図

Project Hub の DB 設計のたたき台です。テーブルを変えるときは、先にこの図を直して合意し、その後に `api/Domain/Entities.cs` と `api/Data/AppDbContext.cs` を変更します。

- 図の列名は、PostgreSQL 上の名前ではなく C# のプロパティ名で書いています
- 「予定」は、デモの後に足す予定のもので、まだ実装していません。詳細は[ダッシュボードの Entity 設計](./superpowers/specs/2026-07-04-dashboard-entities-design.md)を参照してください
- 印のないものは実装済みです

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
    BoardStatus ||--o{ Issue : "状態"
    Team ||--o{ Sprint : "予定"
    Sprint |o--o{ Issue : "予定"
    Issue ||--o{ Activity : "予定"
    UserAccount ||--o{ Activity : "予定"
    Issue ||--o{ Comment : "予定"
    UserAccount ||--o{ Comment : "予定"
    Comment |o--o| Activity : "予定"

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
        string Category "todo / active / done"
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
        string StatusKey FK "ProjectId と組で BoardStatus を参照"
        string Order
        string AssigneeUserId FK "NULL 可"
        datetime StartsAt "NULL 可"
        datetime TargetDate "NULL 可"
        datetime CreatedAt
        datetime UpdatedAt
        int Priority "0=None, 1=Urgent, 2=High, 3=Medium, 4=Low"
        string SprintId FK "予定, NULL 可"
        int Estimate "予定, NULL 可"
    }
    IssueLabel {
        string IssueId PK, FK
        string LabelId PK, FK
    }
    Sprint {
        string Id PK "予定"
        string TeamId FK
        string Name
        datetime StartsAt
        datetime EndsAt
        string State "planned / active / completed"
    }
    Activity {
        string Id PK "予定"
        string Type "created / moved など"
        string ActorUserId FK
        string IssueId FK
        datetime CreatedAt
        string FromStatusKey "NULL 可"
        string ToStatusKey "NULL 可"
        string CommentId FK "NULL 可"
    }
    Comment {
        string Id PK "予定"
        string IssueId FK
        string AuthorUserId FK
        string BodyHtml
        datetime CreatedAt
        datetime UpdatedAt
    }
```

## ダッシュボードのための項目

| 状況     | 項目                   | 使う場所                                                                     |
| -------- | ---------------------- | ---------------------------------------------------------------------------- |
| 実装済み | `Issue.Priority`       | 優先度の高いタスク、かんばんボード                                           |
| 実装済み | `BoardStatus.Category` | 複数プロジェクトの集計。列の名前が違っても、未着手、作業中、完了で数えられる |
| 予定     | `Sprint`、`SprintId`   | スプリント進捗、バーンダウンチャート                                         |
| 予定     | `Issue.Estimate`       | スプリント進捗、バーンダウンチャート、かんばんボードのストーリーポイント     |
| 予定     | `Activity`             | 最近のアクティビティ、前回比、バーンダウンチャートの日ごとの推移             |
| 予定     | `Comment`              | 課題の詳細でのコメント                                                       |

スプリント系は、デモでは mock のまま見せます。「レビュー」の列は `BoardStatus` の行を増やせば表現できるため、テーブルの変更は不要です。

## 決めたこと

- **`Issue.StatusKey`**: `ProjectId` との組で `BoardStatus` を参照する外部キーにした。別プロジェクトの状態や、存在しない状態は保存できない
- **`Issue.TeamId`**: `Project.TeamId` と重複するが、所属チームでの絞り込みに使っているため残す。プロジェクトのチームを変える機能を作るときは、一緒に更新する
- **`Issue.State`**: API の検索条件に使っているため残す。課題の移動時に、移動先の `BoardStatus.Category` が done なら closed、それ以外は open にする
- **スキーマの更新方法**: EF Core migration で管理し、API の起動時に未適用分を適用する
