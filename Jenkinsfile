pipeline {
    agent any

    stages {
        stage('Checkout') {
            steps {
                echo 'Checking out develop...'
                checkout scm
            }
        }

        stage('Docker Build') {
            steps {
                echo 'Building backend Docker image...'
                sh 'docker build -t tuteclass-backend:develop .'
            }
        }
    }

    post {
        success {
            echo 'CI build completed successfully.'
        }

        failure {
            echo 'CI build failed.'
        }
    }
}